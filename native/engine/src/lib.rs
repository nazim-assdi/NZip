use std::{
    cell::RefCell,
    ffi::{c_char, CStr, CString},
    fs::{self, File, Metadata, OpenOptions},
    io::{Read, Write},
    path::{Component, Path, PathBuf},
    panic::{catch_unwind, AssertUnwindSafe},
    sync::atomic::{AtomicU64, Ordering},
};

use zip::ZipArchive;

mod formats;
mod advanced;

const MAX_ENTRIES: usize = 1_000_000;
const MAX_TOTAL_UNCOMPRESSED: u64 = 4 * 1024 * 1024 * 1024 * 1024;
const COPY_BUFFER_BYTES: usize = 1024 * 1024;
const NZIP_OK: i32 = 0;
const NZIP_ERROR: i32 = 1;
const NZIP_ENCRYPTED_FALLBACK: i32 = 2;

static TEMP_COUNTER: AtomicU64 = AtomicU64::new(1);

thread_local! {
    static LAST_ERROR: RefCell<CString> = RefCell::new(CString::default());
}

#[derive(Debug)]
enum EngineError {
    Encrypted,
    Message(String),
}

type EngineResult<T> = Result<T, EngineError>;

impl From<std::io::Error> for EngineError {
    fn from(value: std::io::Error) -> Self {
        Self::Message(value.to_string())
    }
}

impl From<zip::result::ZipError> for EngineError {
    fn from(value: zip::result::ZipError) -> Self {
        Self::Message(value.to_string())
    }
}

fn message(text: impl Into<String>) -> EngineError {
    EngineError::Message(text.into())
}

fn validate_entry_name(name: &str) -> EngineResult<PathBuf> {
    if name.is_empty() || name.contains('\0') {
        return Err(message("Archive contains an empty or invalid entry name."));
    }

    // Treat both separators as separators on every platform. This prevents a
    // Windows-style traversal path from being considered a harmless filename
    // when the same archive is inspected on another operating system.
    let normalized = name.replace('\\', "/");
    if normalized.starts_with('/') || normalized.starts_with("//") {
        return Err(message("Archive contains an absolute path."));
    }

    let is_directory = normalized.ends_with('/');
    let body = if is_directory {
        normalized.trim_end_matches('/')
    } else {
        normalized.as_str()
    };

    if body.is_empty() {
        return Err(message("Archive contains an invalid root entry."));
    }

    let segments: Vec<&str> = body.split('/').collect();
    for segment in &segments {
        if segment.is_empty()
            || *segment == "."
            || *segment == ".."
            || segment.contains(':')
            || segment.ends_with('.')
            || segment.ends_with(' ')
            || segment.chars().any(|c| c.is_control() || c == '\0')
            || is_windows_device_name(segment)
        {
            return Err(message(format!("Archive contains an unsafe path segment: {segment}")));
        }
    }

    let relative = PathBuf::from(body);
    if relative.is_absolute()
        || relative.components().any(|part| !matches!(part, Component::Normal(_)))
    {
        return Err(message("Archive entry is not a safe relative path."));
    }

    Ok(relative)
}

fn is_windows_device_name(segment: &str) -> bool {
    let base = segment.split('.').next().unwrap_or(segment);
    let upper = base.to_ascii_uppercase();
    matches!(upper.as_str(), "CON" | "PRN" | "AUX" | "NUL")
        || (upper.len() == 4
            && (upper.starts_with("COM") || upper.starts_with("LPT"))
            && matches!(upper.as_bytes()[3], b'1'..=b'9'))
}

#[cfg(windows)]
fn is_reparse_point(metadata: &Metadata) -> bool {
    use std::os::windows::fs::MetadataExt;
    metadata.file_attributes() & 0x400 != 0 // FILE_ATTRIBUTE_REPARSE_POINT
}

#[cfg(not(windows))]
fn is_reparse_point(metadata: &Metadata) -> bool {
    metadata.file_type().is_symlink()
}

fn ensure_safe_directory(root: &Path, relative: &Path) -> EngineResult<()> {
    let mut current = root.to_path_buf();

    for component in relative.components() {
        let Component::Normal(segment) = component else {
            return Err(message("Unsafe directory component encountered."));
        };
        current.push(segment);

        match fs::symlink_metadata(&current) {
            Ok(metadata) => {
                if is_reparse_point(&metadata) || !metadata.is_dir() {
                    return Err(message(format!(
                        "Refusing to write through a link or non-directory: {}",
                        current.display()
                    )));
                }
            }
            Err(error) if error.kind() == std::io::ErrorKind::NotFound => {
                fs::create_dir(&current)?;
                let metadata = fs::symlink_metadata(&current)?;
                if is_reparse_point(&metadata) || !metadata.is_dir() {
                    return Err(message("A newly created extraction directory is not safe."));
                }
            }
            Err(error) => return Err(error.into()),
        }
    }

    Ok(())
}

fn ensure_safe_file_target(target: &Path) -> EngineResult<()> {
    match fs::symlink_metadata(target) {
        Ok(metadata) => {
            if is_reparse_point(&metadata) || !metadata.is_file() {
                return Err(message(format!(
                    "Refusing to replace a link or non-file: {}",
                    target.display()
                )));
            }
        }
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => {}
        Err(error) => return Err(error.into()),
    }
    Ok(())
}

fn validate_archive(archive: &mut ZipArchive<File>) -> EngineResult<()> {
    if archive.len() > MAX_ENTRIES {
        return Err(message("Archive contains more than the supported entry limit."));
    }

    let mut total_size = 0_u64;

    for index in 0..archive.len() {
        let entry = archive.by_index(index)?;
        if entry.encrypted() {
            // Keep encrypted ZIP handling on the existing compatibility
            // engine until the Rust AES implementation has been independently
            // reviewed and validated.
            return Err(EngineError::Encrypted);
        }
        if entry.is_symlink() {
            return Err(message("Symbolic-link entries are blocked for safety."));
        }

        let name = entry.name()?.to_owned();
        validate_entry_name(&name)?;
        total_size = total_size
            .checked_add(entry.size())
            .ok_or_else(|| message("Archive size metadata overflowed."))?;
        if total_size > MAX_TOTAL_UNCOMPRESSED {
            return Err(message("Archive exceeds the 4 TiB extraction safety ceiling."));
        }
    }

    Ok(())
}

fn create_temp_file(parent: &Path) -> EngineResult<(PathBuf, File)> {
    for _ in 0..64 {
        let serial = TEMP_COUNTER.fetch_add(1, Ordering::Relaxed);
        let name = format!(".nzip-{}-{serial}.partial", std::process::id());
        let path = parent.join(name);
        match OpenOptions::new().write(true).create_new(true).open(&path) {
            Ok(file) => return Ok((path, file)),
            Err(error) if error.kind() == std::io::ErrorKind::AlreadyExists => continue,
            Err(error) => return Err(error.into()),
        }
    }

    Err(message("Could not allocate a temporary extraction file."))
}

fn copy_entry<R: Read, W: Write>(input: &mut R, output: &mut W, expected_size: u64) -> EngineResult<u32> {
    let mut buffer = vec![0_u8; COPY_BUFFER_BYTES];
    let mut written = 0_u64;
    let mut crc = crc32fast::Hasher::new();

    loop {
        let count = input.read(&mut buffer)?;
        if count == 0 {
            break;
        }
        written = written
            .checked_add(count as u64)
            .ok_or_else(|| message("Extracted file size overflowed."))?;
        if written > expected_size {
            return Err(message("Entry expanded beyond its declared size."));
        }
        crc.update(&buffer[..count]);
        output.write_all(&buffer[..count])?;
    }

    if written != expected_size {
        return Err(message("Entry data length does not match its archive metadata."));
    }

    Ok(crc.finalize())
}

fn extract_zip(archive_path: &Path, destination: &Path) -> EngineResult<()> {
    let source = File::open(archive_path)?;
    let mut archive = ZipArchive::new(source)?;

    // Preflight every entry before writing the first byte. Encrypted ZIPs are
    // routed to the existing SharpCompress path without partial extraction.
    validate_archive(&mut archive)?;

    if !destination.exists() {
        fs::create_dir_all(destination)?;
    }
    let destination_metadata = fs::symlink_metadata(destination)?;
    if is_reparse_point(&destination_metadata) || !destination_metadata.is_dir() {
        return Err(message("The selected destination must be a normal directory."));
    }
    let root = fs::canonicalize(destination)?;

    for index in 0..archive.len() {
        let mut entry = archive.by_index(index)?;
        let name = entry.name()?.to_owned();
        let relative = validate_entry_name(&name)?;

        if entry.is_symlink() {
            return Err(message("Symbolic-link entries are blocked for safety."));
        }

        if entry.is_dir() || name.ends_with('/') || name.ends_with('\\') {
            ensure_safe_directory(&root, &relative)?;
            continue;
        }

        let parent = relative.parent().unwrap_or_else(|| Path::new(""));
        ensure_safe_directory(&root, parent)?;

        let target = root.join(&relative);
        if !target.starts_with(&root) {
            return Err(message("Archive entry resolves outside the selected destination."));
        }
        ensure_safe_file_target(&target)?;

        let parent_path = target.parent().ok_or_else(|| message("Invalid output path."))?;
        let (temporary_path, mut output) = create_temp_file(parent_path)?;

        let write_result = (|| -> EngineResult<()> {
            let expected_size = entry.size();
            let expected_crc = entry.crc32();
            let actual_crc = copy_entry(&mut entry, &mut output, expected_size)?;
            if actual_crc != expected_crc {
                return Err(message("ZIP entry CRC32 verification failed."));
            }
            output.flush()?;
            output.sync_all()?;
            drop(output);
            ensure_safe_file_target(&target)?;
            if target.exists() {
                fs::remove_file(&target)?;
            }
            // Temporary and final files share a directory, so the rename is
            // a same-volume atomic commit on supported filesystems.
            fs::rename(&temporary_path, &target)?;
            Ok(())
        })();

        if write_result.is_err() {
            let _ = fs::remove_file(&temporary_path);
        }
        write_result?;
    }

    Ok(())
}

fn set_last_error(text: &str) {
    let cleaned = text.replace('\0', "�");
    let value = CString::new(cleaned).unwrap_or_default();
    LAST_ERROR.with(|slot| *slot.borrow_mut() = value);
}

fn ffi_string(pointer: *const c_char, label: &str) -> Result<String, String> {
    if pointer.is_null() {
        return Err(format!("{label} was null."));
    }
    // The caller must pass a valid NUL-terminated UTF-8 string.
    let value = unsafe { CStr::from_ptr(pointer) };
    value
        .to_str()
        .map(str::to_owned)
        .map_err(|_| format!("{label} was not valid UTF-8."))
}

#[no_mangle]
pub extern "C" fn nzip_engine_version() -> *const c_char {
    static VERSION: &[u8] = b"0.2.0\0";
    VERSION.as_ptr().cast()
}

#[no_mangle]
pub extern "C" fn nzip_last_error_message() -> *const c_char {
    LAST_ERROR.with(|slot| slot.borrow().as_ptr())
}

/// Extracts an unencrypted ZIP archive with path validation and per-file
/// temporary staging. Returns 0 on success, 2 when the archive is encrypted
/// (caller should use the compatibility engine), and 1 on validation/I/O error.
#[no_mangle]
pub unsafe extern "C" fn nzip_extract_zip(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    let result = catch_unwind(AssertUnwindSafe(|| {
        let archive_path = ffi_string(archive_path, "Archive path").map_err(message)?;
        let destination = ffi_string(destination, "Destination path").map_err(message)?;
        extract_zip(Path::new(&archive_path), Path::new(&destination))
    }));

    match result {
        Ok(Ok(())) => {
            set_last_error("");
            NZIP_OK
        }
        Ok(Err(EngineError::Encrypted)) => {
            set_last_error("Encrypted ZIP is routed to the compatibility engine.");
            NZIP_ENCRYPTED_FALLBACK
        }
        Ok(Err(EngineError::Message(error))) => {
            set_last_error(&error);
            NZIP_ERROR
        }
        Err(payload) => {
            let detail = payload
                .downcast_ref::<&str>()
                .map(|value| (*value).to_owned())
                .or_else(|| payload.downcast_ref::<String>().cloned())
                .unwrap_or_else(|| "Native archive engine panicked.".to_owned());
            set_last_error(&detail);
            NZIP_ERROR
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn accepts_normal_relative_entries() {
        assert_eq!(
            validate_entry_name("folder/sub-folder/file.txt").unwrap(),
            PathBuf::from("folder/sub-folder/file.txt")
        );
        assert_eq!(
            validate_entry_name("folder/").unwrap(),
            PathBuf::from("folder")
        );
    }

    #[test]
    fn rejects_traversal_and_absolute_paths() {
        for name in [
            "../outside.txt",
            "folder/../../outside.txt",
            "/rooted.txt",
            "\\\\server\\share\\file.txt",
            "C:\\Windows\\system.ini",
            "folder\\..\\outside.txt",
        ] {
            assert!(validate_entry_name(name).is_err(), "accepted {name}");
        }
    }

    #[test]
    fn rejects_windows_special_names_and_streams() {
        for name in ["CON.txt", "NUL", "folder/file:stream", "trailing. ", "a//b"] {
            assert!(validate_entry_name(name).is_err(), "accepted {name}");
        }
    }
}


fn ffi_operation<F>(operation: F) -> i32
where
    F: FnOnce() -> Result<(), String>,
{
    match catch_unwind(AssertUnwindSafe(operation)) {
        Ok(Ok(())) => {
            set_last_error("");
            NZIP_OK
        }
        Ok(Err(error)) => {
            set_last_error(&error);
            NZIP_ERROR
        }
        Err(payload) => {
            let detail = payload
                .downcast_ref::<&str>()
                .map(|value| (*value).to_owned())
                .or_else(|| payload.downcast_ref::<String>().cloned())
                .unwrap_or_else(|| "Native archive engine panicked.".to_owned());
            set_last_error(&detail);
            NZIP_ERROR
        }
    }
}

unsafe fn ffi_path_list(pointer: *const *const c_char, count: usize) -> Result<Vec<String>, String> {
    if pointer.is_null() || count == 0 || count > MAX_ENTRIES {
        return Err("Invalid source path list.".into());
    }
    let pointers = std::slice::from_raw_parts(pointer, count);
    pointers
        .iter()
        .map(|item| ffi_string(*item, "Source path"))
        .collect()
}

unsafe fn ffi_optional_string(pointer: *const c_char, label: &str) -> Result<Option<String>, String> {
    if pointer.is_null() {
        Ok(None)
    } else {
        ffi_string(pointer, label).map(Some)
    }
}

#[no_mangle]
pub unsafe extern "C" fn nzip_extract_7z(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    let result = ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "Archive path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_7z(&archive_path, &destination)
    });
    if result == NZIP_ERROR {
        // The existing SharpCompress path remains the password/compatibility
        // handler. Let it retry encrypted or unsupported 7z variants.
        NZIP_ENCRYPTED_FALLBACK
    } else {
        result
    }
}

#[no_mangle]
pub unsafe extern "C" fn nzip_extract_tar(
    archive_path: *const c_char,
    destination: *const c_char,
    compression: u32,
) -> i32 {
    ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "Archive path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_tar(&archive_path, &destination, compression)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_extract_gzip_file(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "Compressed file path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_gzip_file(&archive_path, &destination)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_extract_zstd_file(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "Compressed file path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_zstd_file(&archive_path, &destination)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_create_zip(
    source_paths: *const *const c_char,
    source_count: usize,
    output_path: *const c_char,
    base_directory: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let sources = ffi_path_list(source_paths, source_count)?;
        let output = ffi_string(output_path, "Output archive path")?;
        let base = ffi_optional_string(base_directory, "Base directory")?;
        formats::create_zip(&sources, &output, base.as_deref())
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_create_7z(
    source_paths: *const *const c_char,
    source_count: usize,
    output_path: *const c_char,
    base_directory: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let sources = ffi_path_list(source_paths, source_count)?;
        let output = ffi_string(output_path, "Output archive path")?;
        let base = ffi_optional_string(base_directory, "Base directory")?;
        formats::create_7z(&sources, &output, base.as_deref())
    })
}


#[no_mangle]
pub unsafe extern "C" fn nzip_create_tar(
    source_paths: *const *const c_char,
    source_count: usize,
    output_path: *const c_char,
    base_directory: *const c_char,
    compression: u32,
) -> i32 {
    ffi_operation(|| {
        let sources = ffi_path_list(source_paths, source_count)?;
        let output = ffi_string(output_path, "Output archive path")?;
        let base = ffi_optional_string(base_directory, "Base directory")?;
        formats::create_tar(&sources, &output, base.as_deref(), compression)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_create_zstd_file(
    input_path: *const c_char,
    output_path: *const c_char,
    level: i32,
) -> i32 {
    ffi_operation(|| {
        let input = ffi_string(input_path, "Input file path")?;
        let output = ffi_string(output_path, "Output file path")?;
        formats::create_zstd_file(&input, &output, level)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_verify_zip(archive_path: *const c_char) -> i32 {
    let result = catch_unwind(AssertUnwindSafe(|| {
        let archive_path = ffi_string(archive_path, "Archive path")?;
        formats::verify_zip(&archive_path)
    }));
    match result {
        Ok(Ok(())) => {
            set_last_error("");
            NZIP_OK
        }
        Ok(Err(error)) if error.starts_with("Encrypted ZIP") => {
            set_last_error(&error);
            NZIP_ENCRYPTED_FALLBACK
        }
        Ok(Err(error)) => {
            set_last_error(&error);
            NZIP_ERROR
        }
        Err(_) => {
            set_last_error("Native ZIP verification panicked.");
            NZIP_ERROR
        }
    }
}

#[no_mangle]
pub unsafe extern "C" fn nzip_verify_7z(archive_path: *const c_char) -> i32 {
    let result = ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "Archive path")?;
        formats::verify_7z(&archive_path)
    });
    if result == NZIP_ERROR { NZIP_ENCRYPTED_FALLBACK } else { result }
}

#[no_mangle]
pub unsafe extern "C" fn nzip_sha256_file(
    file_path: *const c_char,
    output_hex: *mut c_char,
    output_capacity: usize,
) -> i32 {
    ffi_operation(|| {
        if output_hex.is_null() || output_capacity < 65 {
            return Err("SHA-256 output buffer must hold at least 65 bytes.".into());
        }
        let file_path = ffi_string(file_path, "File path")?;
        let digest = formats::sha256_file(&file_path)?;
        let bytes = digest.as_bytes();
        std::ptr::copy_nonoverlapping(bytes.as_ptr(), output_hex.cast::<u8>(), bytes.len());
        *output_hex.add(bytes.len()) = 0;
        Ok(())
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_verify_sha256(
    file_path: *const c_char,
    expected_hex: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let file_path = ffi_string(file_path, "File path")?;
        let expected = ffi_string(expected_hex, "Expected SHA-256")?;
        formats::verify_sha256(&file_path, &expected)
    })
}


#[no_mangle]
pub unsafe extern "C" fn nzip_extract_bzip2_file(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "Compressed file path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_bzip2_file(&archive_path, &destination)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_extract_xz_file(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "Compressed file path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_xz_file(&archive_path, &destination)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_extract_cab(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "CAB file path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_cab(&archive_path, &destination)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_extract_iso(
    archive_path: *const c_char,
    destination: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive_path = ffi_string(archive_path, "ISO file path")?;
        let destination = ffi_string(destination, "Destination path")?;
        formats::extract_iso(&archive_path, &destination)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_create_bzip2_file(
    input_path: *const c_char,
    output_path: *const c_char,
    level: u32,
) -> i32 {
    ffi_operation(|| {
        let input = ffi_string(input_path, "Input file path")?;
        let output = ffi_string(output_path, "Output file path")?;
        formats::create_bzip2_file(&input, &output, level)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_create_xz_file(
    input_path: *const c_char,
    output_path: *const c_char,
    level: u32,
) -> i32 {
    ffi_operation(|| {
        let input = ffi_string(input_path, "Input file path")?;
        let output = ffi_string(output_path, "Output file path")?;
        formats::create_xz_file(&input, &output, level)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_create_recovery_file(
    archive_path: *const c_char,
    recovery_path: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive = ffi_string(archive_path, "Archive path")?;
        let recovery = ffi_string(recovery_path, "Recovery path")?;
        advanced::create_recovery_file(&archive, &recovery)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_repair_archive(
    archive_path: *const c_char,
    recovery_path: *const c_char,
    output_path: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let archive = ffi_string(archive_path, "Damaged archive path")?;
        let recovery = ffi_string(recovery_path, "Recovery path")?;
        let output = ffi_string(output_path, "Repair output path")?;
        advanced::repair_archive(&archive, &recovery, &output)
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_split_archive(
    archive_path: *const c_char,
    volume_size: u64,
    output_count: *mut u32,
) -> i32 {
    ffi_operation(|| {
        if output_count.is_null() {
            return Err("Volume count output pointer was null.".into());
        }
        let archive = ffi_string(archive_path, "Archive path")?;
        let count = advanced::split_archive(&archive, volume_size)?;
        *output_count = count;
        Ok(())
    })
}

#[no_mangle]
pub unsafe extern "C" fn nzip_join_archive_volumes(
    first_volume_path: *const c_char,
    output_path: *const c_char,
) -> i32 {
    ffi_operation(|| {
        let first = ffi_string(first_volume_path, "First volume path")?;
        let output = ffi_string(output_path, "Joined archive output path")?;
        advanced::join_archive_volumes(&first, &output)
    })
}


/// Writes a UTF-8 text preview into caller-owned memory. Returns NZIP_ERROR
/// when the buffer is too small; the required byte count can be obtained from
/// the last-error string. The output buffer is always NUL-terminated on success.
#[no_mangle]
pub unsafe extern "C" fn nzip_preview_archive(
    archive_path: *const c_char,
    output_text: *mut c_char,
    output_capacity: usize,
) -> i32 {
    ffi_operation(|| {
        if output_text.is_null() || output_capacity == 0 {
            return Err("Preview output buffer is missing.".into());
        }
        let archive = ffi_string(archive_path, "Archive path")?;
        let preview = formats::preview_archive(&archive)?;
        let bytes = preview.as_bytes();
        if bytes.len().saturating_add(1) > output_capacity {
            return Err(format!(
                "Preview buffer too small. Required at least {} bytes.",
                bytes.len().saturating_add(1)
            ));
        }
        std::ptr::copy_nonoverlapping(bytes.as_ptr(), output_text.cast::<u8>(), bytes.len());
        *output_text.add(bytes.len()) = 0;
        Ok(())
    })
}
