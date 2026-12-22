use std::{
    collections::HashSet,
    fs::{self, File, Metadata, OpenOptions},
    io::{self, Read, Seek, SeekFrom, Write},
    path::{Component, Path, PathBuf},
    sync::atomic::{AtomicU64, Ordering},
};

use crc32fast::Hasher as Crc32;
use bzip2::{read::BzDecoder, write::BzEncoder, Compression as BzCompression};
use cabinet::Cabinet;
use flate2::read::GzDecoder;
use sha2::{Digest, Sha256};
use sevenz_rust2::{
    encoder_options::Lzma2Options,
    ArchiveEntry, ArchiveWriter, ExtractLimits, SourceReader,
};
use xz2::{read::XzDecoder, write::XzEncoder};
use zip::{
    write::SimpleFileOptions, CompressionMethod, ZipArchive, ZipWriter,
};

const BUFFER_SIZE: usize = 1024 * 1024;
const MAX_ENTRIES: usize = 1_000_000;
const MAX_TOTAL_SIZE: u64 = 4 * 1024 * 1024 * 1024 * 1024;
const SEVEN_Z_MEMORY_LIMIT_KB: usize = 256 * 1024;

static TEMP_ID: AtomicU64 = AtomicU64::new(1);

type Result<T> = std::result::Result<T, String>;

fn io_error(error: impl std::fmt::Display) -> String {
    error.to_string()
}

fn safe_relative_name(name: &str) -> Result<PathBuf> {
    if name.is_empty() || name.contains('\0') {
        return Err("Archive contains an empty or invalid path.".into());
    }

    let normalized = name.replace('\\', "/");
    if normalized.starts_with('/') || Path::new(&normalized).is_absolute() {
        return Err("Archive contains an absolute path.".into());
    }

    let trimmed = normalized.trim_end_matches('/');
    if trimmed.is_empty() {
        return Err("Archive contains an invalid root entry.".into());
    }

    let mut result = PathBuf::new();
    for segment in trimmed.split('/') {
        let upper = segment.split('.').next().unwrap_or(segment).to_ascii_uppercase();
        let reserved = matches!(upper.as_str(), "CON" | "PRN" | "AUX" | "NUL")
            || (upper.len() == 4
                && (upper.starts_with("COM") || upper.starts_with("LPT"))
                && matches!(upper.as_bytes()[3], b'1'..=b'9'));

        if segment.is_empty()
            || segment == "."
            || segment == ".."
            || segment.contains(':')
            || segment.ends_with('.')
            || segment.ends_with(' ')
            || segment.chars().any(|character| character.is_control())
            || reserved
        {
            return Err(format!("Archive contains an unsafe path segment: {segment}"));
        }
        result.push(segment);
    }

    if result.is_absolute()
        || result.components().any(|component| !matches!(component, Component::Normal(_)))
    {
        return Err("Archive path is not a safe relative path.".into());
    }
    Ok(result)
}

#[cfg(windows)]
fn is_link_or_reparse(metadata: &Metadata) -> bool {
    use std::os::windows::fs::MetadataExt;
    metadata.file_attributes() & 0x400 != 0
}

#[cfg(not(windows))]
fn is_link_or_reparse(metadata: &Metadata) -> bool {
    metadata.file_type().is_symlink()
}

fn ensure_directory(root: &Path, relative: &Path) -> Result<PathBuf> {
    let root = fs::canonicalize(root).map_err(io_error)?;
    let mut current = root.clone();

    for component in relative.components() {
        let Component::Normal(segment) = component else {
            return Err("Unsafe directory path component.".into());
        };
        current.push(segment);

        match fs::symlink_metadata(&current) {
            Ok(metadata) => {
                if is_link_or_reparse(&metadata) || !metadata.is_dir() {
                    return Err(format!("Refusing to write through a link or non-directory: {}", current.display()));
                }
            }
            Err(error) if error.kind() == io::ErrorKind::NotFound => {
                fs::create_dir(&current).map_err(io_error)?;
                let metadata = fs::symlink_metadata(&current).map_err(io_error)?;
                if is_link_or_reparse(&metadata) || !metadata.is_dir() {
                    return Err("New extraction directory failed its safety check.".into());
                }
            }
            Err(error) => return Err(io_error(error)),
        }
    }
    Ok(current)
}

fn ensure_safe_parent(root: &Path, parent: &Path) -> Result<()> {
    let relative = parent.strip_prefix(root).map_err(io_error)?;
    ensure_directory(root, relative).map(|_| ())
}

fn check_file_target(target: &Path) -> Result<()> {
    match fs::symlink_metadata(target) {
        Ok(metadata) => {
            if is_link_or_reparse(&metadata) || !metadata.is_file() {
                return Err(format!("Refusing to replace a link or non-file: {}", target.display()));
            }
        }
        Err(error) if error.kind() == io::ErrorKind::NotFound => {}
        Err(error) => return Err(io_error(error)),
    }
    Ok(())
}

fn copy_stream<R: Read, W: Write>(
    input: &mut R,
    output: &mut W,
    expected_size: Option<u64>,
) -> Result<(u64, u32)> {
    let mut buffer = vec![0_u8; BUFFER_SIZE];
    let mut total = 0_u64;
    let mut crc = Crc32::new();

    loop {
        let read = input.read(&mut buffer).map_err(io_error)?;
        if read == 0 {
            break;
        }
        total = total
            .checked_add(read as u64)
            .ok_or_else(|| "Expanded file size overflowed.".to_owned())?;
        if let Some(expected) = expected_size {
            if total > expected {
                return Err("Expanded file exceeded its declared size.".into());
            }
        }
        crc.update(&buffer[..read]);
        output.write_all(&buffer[..read]).map_err(io_error)?;
    }

    if let Some(expected) = expected_size {
        if total != expected {
            return Err("Extracted file length did not match archive metadata.".into());
        }
    }
    Ok((total, crc.finalize()))
}

fn write_stream_atomically<R: Read>(
    root: &Path,
    relative: &Path,
    input: &mut R,
    expected_size: Option<u64>,
) -> Result<(u64, u32)> {
    let parent_relative = relative.parent().unwrap_or_else(|| Path::new(""));
    let parent = ensure_directory(root, parent_relative)?;
    let target = root.join(relative);
    if !target.starts_with(root) {
        return Err("Output path escapes the selected destination.".into());
    }
    check_file_target(&target)?;

    let temporary = parent.join(format!(
        ".nzip-{}-{}.partial",
        std::process::id(),
        TEMP_ID.fetch_add(1, Ordering::Relaxed)
    ));

    let result = (|| -> Result<(u64, u32)> {
        let mut output = OpenOptions::new()
            .write(true)
            .create_new(true)
            .open(&temporary)
            .map_err(io_error)?;
        let copied = copy_stream(input, &mut output, expected_size)?;
        output.flush().map_err(io_error)?;
        output.sync_all().map_err(io_error)?;
        drop(output);

        check_file_target(&target)?;
        if target.exists() {
            fs::remove_file(&target).map_err(io_error)?;
        }
        fs::rename(&temporary, &target).map_err(io_error)?;
        Ok(copied)
    })();

    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}

fn prepare_destination(path: &Path) -> Result<PathBuf> {
    fs::create_dir_all(path).map_err(io_error)?;
    let metadata = fs::symlink_metadata(path).map_err(io_error)?;
    if is_link_or_reparse(&metadata) || !metadata.is_dir() {
        return Err("Destination must be a normal directory, not a link.".into());
    }
    fs::canonicalize(path).map_err(io_error)
}

fn new_temp_path(parent: &Path, extension: &str) -> Result<PathBuf> {
    for _ in 0..64 {
        let serial = TEMP_ID.fetch_add(1, Ordering::Relaxed);
        let path = parent.join(format!(
            ".nzip-{}-{serial}.{extension}.partial",
            std::process::id()
        ));
        match OpenOptions::new().write(true).create_new(true).open(&path) {
            Ok(file) => {
                drop(file);
                return Ok(path);
            }
            Err(error) if error.kind() == io::ErrorKind::AlreadyExists => continue,
            Err(error) => return Err(io_error(error)),
        }
    }
    Err("Could not allocate a temporary archive file.".into())
}

fn commit_archive_file(temporary: &Path, output: &Path) -> Result<()> {
    let parent = output.parent().ok_or_else(|| "Output archive has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    if fs::symlink_metadata(output).is_ok() {
        let metadata = fs::symlink_metadata(output).map_err(io_error)?;
        if is_link_or_reparse(&metadata) || !metadata.is_file() {
            return Err("Refusing to overwrite an output link or non-file.".into());
        }
        fs::remove_file(output).map_err(io_error)?;
    }
    fs::rename(temporary, output).map_err(io_error)
}

#[derive(Clone)]
struct SourceItem {
    path: PathBuf,
    name: String,
    is_directory: bool,
}

fn collect_sources(paths: &[String], base_directory: Option<&str>, output: &Path) -> Result<Vec<SourceItem>> {
    if paths.is_empty() {
        return Err("Select at least one file or folder.".into());
    }

    let base = match base_directory {
        Some(value) if !value.trim().is_empty() => Some(fs::canonicalize(value).map_err(io_error)?),
        _ => None,
    };
    let mut output_items = Vec::new();

    fn visit(
        path: &Path,
        archive_name: String,
        output: &Path,
        result: &mut Vec<SourceItem>,
    ) -> Result<()> {
        let metadata = fs::symlink_metadata(path).map_err(io_error)?;
        if is_link_or_reparse(&metadata) {
            return Err(format!("Symbolic links are not added to archives: {}", path.display()));
        }
        let name = archive_name.trim_end_matches('/').to_owned();
        if !name.is_empty() {
            safe_relative_name(&name)?;
        }

        if metadata.is_dir() {
            if !name.is_empty() {
                result.push(SourceItem { path: path.to_path_buf(), name: name.clone(), is_directory: true });
            }
            let mut children = fs::read_dir(path)
                .map_err(io_error)?
                .map(|item| item.map(|entry| entry.path()).map_err(io_error))
                .collect::<Result<Vec<_>>>()?;
            children.sort();
            for child in children {
                if fs::canonicalize(&child).ok().as_deref() == fs::canonicalize(output).ok().as_deref() {
                    continue;
                }
                let child_name = if name.is_empty() {
                    child.file_name().unwrap_or_default().to_string_lossy().into_owned()
                } else {
                    format!("{name}/{}", child.file_name().unwrap_or_default().to_string_lossy())
                };
                visit(&child, child_name, output, result)?;
            }
        } else if metadata.is_file() {
            result.push(SourceItem { path: path.to_path_buf(), name, is_directory: false });
        } else {
            return Err(format!("Unsupported special file in source selection: {}", path.display()));
        }
        Ok(())
    }

    for value in paths {
        let path = fs::canonicalize(value).map_err(io_error)?;
        let metadata = fs::symlink_metadata(&path).map_err(io_error)?;
        if is_link_or_reparse(&metadata) {
            return Err(format!("Symbolic links are not added to archives: {}", path.display()));
        }

        let name = if let Some(base) = &base {
            let relative = path.strip_prefix(base).map_err(|_| {
                format!("Selected input is outside the base folder: {}", path.display())
            })?;
            relative.to_string_lossy().replace('\\', "/")
        } else if metadata.is_dir() {
            path.file_name().unwrap_or_default().to_string_lossy().into_owned()
        } else {
            path.file_name().unwrap_or_default().to_string_lossy().into_owned()
        };
        visit(&path, name, output, &mut output_items)?;
    }

    let mut names = HashSet::new();
    for item in &output_items {
        let key = item.name.to_ascii_lowercase();
        if !names.insert(key) {
            return Err(format!("Two selected files have the same archive path: {}", item.name));
        }
    }

    Ok(output_items)
}

pub fn create_zip(paths: &[String], output: &str, base_directory: Option<&str>) -> Result<()> {
    let target = Path::new(output);
    let parent = target.parent().ok_or_else(|| "Output archive has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let temporary = new_temp_path(parent, "zip")?;

    let result = (|| -> Result<()> {
        let sources = collect_sources(paths, base_directory, target)?;
        let file = OpenOptions::new().read(true).write(true).open(&temporary).map_err(io_error)?;
        let mut writer = ZipWriter::new(file);
        let options = SimpleFileOptions::default()
            .compression_method(CompressionMethod::Deflated)
            .large_file(true)
            .compression_level(Some(6));

        for item in sources {
            let name = if item.is_directory { format!("{}/", item.name) } else { item.name.clone() };
            if item.is_directory {
                writer.add_directory(name, options).map_err(io_error)?;
            } else {
                writer.start_file(name, options).map_err(io_error)?;
                let mut source = File::open(&item.path).map_err(io_error)?;
                let mut buffer = vec![0_u8; BUFFER_SIZE];
                loop {
                    let read = source.read(&mut buffer).map_err(io_error)?;
                    if read == 0 { break; }
                    writer.write_all(&buffer[..read]).map_err(io_error)?;
                }
            }
        }

        let file = writer.finish().map_err(io_error)?;
        file.sync_all().map_err(io_error)?;
        commit_archive_file(&temporary, target)
    })();

    if result.is_err() { let _ = fs::remove_file(&temporary); }
    result
}

pub fn create_7z(paths: &[String], output: &str, base_directory: Option<&str>) -> Result<()> {
    let target = Path::new(output);
    let parent = target.parent().ok_or_else(|| "Output archive has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let temporary = new_temp_path(parent, "7z")?;

    let result = (|| -> Result<()> {
        let sources = collect_sources(paths, base_directory, target)?;
        let mut writer = ArchiveWriter::create(&temporary).map_err(io_error)?;
        let threads = std::thread::available_parallelism()
            .map(|value| value.get() as u32)
            .unwrap_or(2)
            .clamp(1, 8);
        // LZMA2 creates independent chunks inside one solid block, allowing
        // the codec to use multiple CPU threads without buffering whole files.
        writer.set_content_methods(vec![
            Lzma2Options::from_level_mt(5, threads, 8 * 1024 * 1024).into()
        ]);

        let mut entries = Vec::with_capacity(sources.len());
        let mut readers: Vec<SourceReader<Box<dyn Read>>> = Vec::with_capacity(sources.len());
        for item in sources {
            if item.is_directory {
                entries.push(ArchiveEntry::new_directory(&item.name));
                readers.push(SourceReader::new(Box::new(io::empty()) as Box<dyn Read>));
            } else {
                entries.push(ArchiveEntry::from_path(&item.path, item.name.clone()));
                let input = File::open(&item.path).map_err(io_error)?;
                readers.push(SourceReader::new(Box::new(input) as Box<dyn Read>));
            }
        }
        writer.push_archive_entries(entries, readers).map_err(io_error)?;
        let file = writer.finish().map_err(io_error)?;
        file.sync_all().map_err(io_error)?;
        commit_archive_file(&temporary, target)
    })();

    if result.is_err() { let _ = fs::remove_file(&temporary); }
    result
}

pub fn extract_7z(archive_path: &str, destination: &str) -> Result<()> {
    let root = prepare_destination(Path::new(destination))?;
    let staging_name = format!(
        ".nzip-stage-{}-{}",
        std::process::id(),
        TEMP_ID.fetch_add(1, Ordering::Relaxed)
    );
    let staging = root.join(staging_name);
    fs::create_dir(&staging).map_err(io_error)?;

    let limits = ExtractLimits::new()
        .max_entries(MAX_ENTRIES)
        .max_total_size(MAX_TOTAL_SIZE)
        .max_memory_kb(SEVEN_Z_MEMORY_LIMIT_KB);

    let extraction = sevenz_rust2::decompress_file_with_limits(archive_path, &staging, limits)
        .map_err(io_error);

    let commit = if extraction.is_ok() {
        commit_staged_tree(&staging, &root)
    } else {
        Err(extraction.err().unwrap_or_else(|| "7z extraction failed.".into()))
    };

    let cleanup = fs::remove_dir_all(&staging).map_err(io_error);
    commit?;
    cleanup?;
    Ok(())
}

fn commit_staged_tree(stage: &Path, destination: &Path) -> Result<()> {
    fn walk(stage: &Path, root: &Path, current: &Path) -> Result<()> {
        let mut children = fs::read_dir(current)
            .map_err(io_error)?
            .map(|item| item.map(|entry| entry.path()).map_err(io_error))
            .collect::<Result<Vec<_>>>()?;
        children.sort();

        for child in children {
            let metadata = fs::symlink_metadata(&child).map_err(io_error)?;
            if is_link_or_reparse(&metadata) {
                return Err("7z archive contains a symbolic link or reparse point.".into());
            }
            let relative = child.strip_prefix(stage).map_err(io_error)?;
            let archive_name = relative.to_string_lossy().replace('\\', "/");
            let safe = safe_relative_name(&archive_name)?;

            if metadata.is_dir() {
                ensure_directory(root, &safe)?;
                walk(stage, root, &child)?;
            } else if metadata.is_file() {
                let mut source = File::open(&child).map_err(io_error)?;
                write_stream_atomically(root, &safe, &mut source, Some(metadata.len()))?;
            } else {
                return Err("7z archive contains an unsupported filesystem entry.".into());
            }
        }
        Ok(())
    }

    walk(stage, destination, stage)
}

fn append_tar_entries<W: Write>(
    builder: &mut tar::Builder<W>,
    sources: &[SourceItem],
) -> Result<()> {
    for item in sources {
        let metadata = fs::symlink_metadata(&item.path).map_err(io_error)?;
        if is_link_or_reparse(&metadata) {
            return Err(format!("Refusing to archive a symbolic link: {}", item.path.display()));
        }

        let mut header = tar::Header::new_gnu();
        header.set_mode(if item.is_directory { 0o755 } else { 0o644 });
        let modified = metadata
            .modified()
            .ok()
            .and_then(|time| time.duration_since(std::time::UNIX_EPOCH).ok())
            .map(|duration| duration.as_secs())
            .unwrap_or(0);
        header.set_mtime(modified);

        if item.is_directory {
            header.set_entry_type(tar::EntryType::Directory);
            header.set_size(0);
            header.set_cksum();
            builder
                .append_data(&mut header, format!("{}/", item.name), io::empty())
                .map_err(io_error)?;
        } else {
            header.set_entry_type(tar::EntryType::Regular);
            header.set_size(metadata.len());
            header.set_cksum();
            let mut source = File::open(&item.path).map_err(io_error)?;
            builder
                .append_data(&mut header, &item.name, &mut source)
                .map_err(io_error)?;
        }
    }
    Ok(())
}

pub fn create_tar(
    paths: &[String],
    output: &str,
    base_directory: Option<&str>,
    compression: u32,
) -> Result<()> {
    let target = Path::new(output);
    let parent = target.parent().ok_or_else(|| "Output archive has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let temporary = new_temp_path(parent, "tar")?;

    let result = (|| -> Result<()> {
        let sources = collect_sources(paths, base_directory, target)?;
        let output_file = File::create(&temporary).map_err(io_error)?;

        match compression {
            0 => {
                let mut builder = tar::Builder::new(output_file);
                append_tar_entries(&mut builder, &sources)?;
                let file = builder.into_inner().map_err(io_error)?;
                file.sync_all().map_err(io_error)?;
            }
            1 => {
                let encoder = flate2::write::GzEncoder::new(
                    output_file,
                    flate2::Compression::default(),
                );
                let mut builder = tar::Builder::new(encoder);
                append_tar_entries(&mut builder, &sources)?;
                let encoder = builder.into_inner().map_err(io_error)?;
                let file = encoder.finish().map_err(io_error)?;
                file.sync_all().map_err(io_error)?;
            }
            2 => {
                let encoder = zstd::stream::write::Encoder::new(output_file, 3).map_err(io_error)?;
                let mut builder = tar::Builder::new(encoder);
                append_tar_entries(&mut builder, &sources)?;
                let encoder = builder.into_inner().map_err(io_error)?;
                let file = encoder.finish().map_err(io_error)?;
                file.sync_all().map_err(io_error)?;
            }
            3 => {
                let encoder = BzEncoder::new(output_file, BzCompression::default());
                let mut builder = tar::Builder::new(encoder);
                append_tar_entries(&mut builder, &sources)?;
                let encoder = builder.into_inner().map_err(io_error)?;
                let file = encoder.finish().map_err(io_error)?;
                file.sync_all().map_err(io_error)?;
            }
            4 => {
                let encoder = XzEncoder::new(output_file, 6);
                let mut builder = tar::Builder::new(encoder);
                append_tar_entries(&mut builder, &sources)?;
                let encoder = builder.into_inner().map_err(io_error)?;
                let file = encoder.finish().map_err(io_error)?;
                file.sync_all().map_err(io_error)?;
            }
            _ => return Err("Unknown TAR compression mode.".into()),
        }

        commit_archive_file(&temporary, target)
    })();

    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}

pub fn create_zstd_file(input_path: &str, output_path: &str, level: i32) -> Result<()> {
    if !(-7..=22).contains(&level) {
        return Err("Zstandard compression level must be between -7 and 22.".into());
    }

    let input_path = Path::new(input_path);
    let target = Path::new(output_path);
    let parent = target.parent().ok_or_else(|| "Output file has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let temporary = new_temp_path(parent, "zst")?;

    let result = (|| -> Result<()> {
        let mut input = File::open(input_path).map_err(io_error)?;
        let output = File::create(&temporary).map_err(io_error)?;
        let mut encoder = zstd::stream::write::Encoder::new(output, level).map_err(io_error)?;
        io::copy(&mut input, &mut encoder).map_err(io_error)?;
        let output = encoder.finish().map_err(io_error)?;
        output.sync_all().map_err(io_error)?;
        commit_archive_file(&temporary, target)
    })();

    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}

pub fn preview_archive(path: &str) -> Result<String> {
    const MAX_PREVIEW_ENTRIES: usize = 350;
    let file_path = Path::new(path);
    let name = file_path.file_name().unwrap_or_default().to_string_lossy();
    let lower = name.to_ascii_lowercase();
    let mut output = String::new();
    output.push_str("NZip Archive Preview\r\n");
    output.push_str(&format!("File: {name}\r\n"));
    output.push_str(&format!("Size: {} bytes\r\n\r\n", fs::metadata(file_path).map_err(io_error)?.len()));

    let mut total = 0_usize;
    let count;

    if lower.ends_with(".zip") {
        let file = File::open(file_path).map_err(io_error)?;
        let mut archive = ZipArchive::new(file).map_err(io_error)?;
        count = archive.len();
        for index in 0..archive.len().min(MAX_PREVIEW_ENTRIES) {
            let entry = archive.by_index(index).map_err(io_error)?;
            let display_name = entry.name().map_err(io_error)?.into_owned();
            let kind = if entry.is_dir() { "[Folder]" } else if entry.encrypted() { "[Encrypted]" } else { "[File]" };
            output.push_str(&format!("{kind}  {display_name}  ({} bytes)\r\n", entry.size()));
            total = total.saturating_add(1);
        }
    } else if lower.ends_with(".7z") {
        let reader = sevenz_rust2::ArchiveReader::open(file_path, sevenz_rust2::Password::empty())
            .map_err(io_error)?;
        let files = &reader.archive().files;
        count = files.len();
        for entry in files.iter().take(MAX_PREVIEW_ENTRIES) {
            let kind = if entry.is_directory { "[Folder]" } else { "[File]" };
            output.push_str(&format!("{kind}  {}  ({} bytes)\r\n", entry.name, entry.size));
            total = total.saturating_add(1);
        }
    } else if lower.ends_with(".cab") {
        let cabinet = Cabinet::open(file_path).map_err(io_error)?;
        count = cabinet.entries().len();
        for entry in cabinet.entries().iter().take(MAX_PREVIEW_ENTRIES) {
            output.push_str(&format!("[File]  {}  ({} bytes)\r\n", entry.name, entry.size));
            total = total.saturating_add(1);
        }
    } else {
        let input: Box<dyn Read> = if lower.ends_with(".tar.gz") || lower.ends_with(".tgz") {
            Box::new(GzDecoder::new(File::open(file_path).map_err(io_error)?))
        } else if lower.ends_with(".tar.bz2") || lower.ends_with(".tbz2") || lower.ends_with(".tbz") {
            Box::new(BzDecoder::new(File::open(file_path).map_err(io_error)?))
        } else if lower.ends_with(".tar.xz") || lower.ends_with(".txz") {
            Box::new(XzDecoder::new(File::open(file_path).map_err(io_error)?))
        } else if lower.ends_with(".tar.zst") || lower.ends_with(".tzst") {
            Box::new(zstd::stream::read::Decoder::new(File::open(file_path).map_err(io_error)?).map_err(io_error)?)
        } else if lower.ends_with(".tar") {
            Box::new(File::open(file_path).map_err(io_error)?)
        } else {
            return Err("Explorer preview is not available for this archive format.".into());
        };

        let mut archive = tar::Archive::new(input);
        let entries = archive.entries().map_err(io_error)?;
        let mut names = Vec::new();
        for item in entries {
            let entry = item.map_err(io_error)?;
            let entry_name = entry.path().map_err(io_error)?.to_string_lossy().into_owned();
            let size = entry.size();
            let is_directory = entry.header().entry_type().is_dir();
            names.push((entry_name, size, is_directory));
            if names.len() >= MAX_PREVIEW_ENTRIES {
                break;
            }
        }
        // Count is approximate for compressed TAR when the preview cap is reached.
        count = names.len();
        for (entry_name, size, is_directory) in names {
            let kind = if is_directory { "[Folder]" } else { "[File]" };
            output.push_str(&format!("{kind}  {entry_name}  ({size} bytes)\r\n"));
            total = total.saturating_add(1);
        }
    }

    output.push_str("\r\n");
    output.push_str(&format!("Showing {total} of {count} entries.\r\n"));
    if count > MAX_PREVIEW_ENTRIES {
        output.push_str("Preview list truncated for performance.\r\n");
    }
    Ok(output)
}

pub fn extract_cab(path: &str, destination: &str) -> Result<()> {
    let mut cabinet = Cabinet::open(Path::new(path)).map_err(io_error)?;
    let members: Vec<(String, u64)> = cabinet.entries().iter()
        .map(|entry| (entry.name.clone(), entry.size as u64))
        .collect();
    if members.len() > MAX_ENTRIES {
        return Err("CAB archive exceeds the entry safety limit.".into());
    }

    let root = prepare_destination(Path::new(destination))?;
    let mut total_size = 0_u64;
    for (name, size) in members {
        let relative = safe_relative_name(&name)?;
        total_size = total_size.checked_add(size)
            .ok_or_else(|| "CAB size metadata overflowed.".to_owned())?;
        if total_size > MAX_TOTAL_SIZE {
            return Err("CAB archive exceeds the extraction size limit.".into());
        }
        let mut member = cabinet.read_file(&name).map_err(io_error)?;
        write_stream_atomically(&root, &relative, &mut member, Some(size))?;
    }
    Ok(())
}

#[derive(Clone)]
struct IsoEntry {
    name: String,
    extent: u32,
    size: u32,
    is_directory: bool,
}

fn iso_decode_name(raw: &[u8], joliet: bool) -> Result<String> {
    let decoded = if joliet {
        if raw.len() % 2 != 0 {
            return Err("ISO Joliet file name has an invalid UTF-16 length.".into());
        }
        let words: Vec<u16> = raw.chunks_exact(2)
            .map(|pair| u16::from_be_bytes([pair[0], pair[1]]))
            .collect();
        String::from_utf16(&words).map_err(io_error)?
    } else {
        raw.iter().map(|value| *value as char).collect()
    };

    let without_version = decoded.split(';').next().unwrap_or(&decoded);
    let name = without_version.trim_end_matches('.');
    if name.is_empty() {
        return Err("ISO contains an empty file name.".into());
    }
    Ok(name.to_owned())
}

fn iso_read_u32_le(data: &[u8]) -> Result<u32> {
    if data.len() < 4 {
        return Err("ISO directory record is truncated.".into());
    }
    Ok(u32::from_le_bytes([data[0], data[1], data[2], data[3]]))
}

fn iso_parse_directory(
    file: &mut File,
    image_len: u64,
    extent: u32,
    size: u32,
    parent: &str,
    joliet: bool,
    depth: usize,
    output: &mut Vec<IsoEntry>,
) -> Result<()> {
    const SECTOR: usize = 2048;
    if depth > 64 || output.len() > MAX_ENTRIES {
        return Err("ISO directory nesting or entry count exceeds the safety limit.".into());
    }
    if size as usize > 64 * 1024 * 1024 {
        return Err("ISO directory table is larger than the 64 MiB safety ceiling.".into());
    }
    let start = (extent as u64).checked_mul(SECTOR as u64)
        .ok_or_else(|| "ISO extent address overflowed.".to_owned())?;
    if start > image_len || (size as u64) > image_len.saturating_sub(start) {
        return Err("ISO directory extent is outside the image.".into());
    }

    let mut directory = vec![0_u8; size as usize];
    file.seek(SeekFrom::Start(start)).map_err(io_error)?;
    file.read_exact(&mut directory).map_err(io_error)?;

    let mut position = 0_usize;
    while position < directory.len() {
        let record_len = directory[position] as usize;
        if record_len == 0 {
            let next_sector = ((position / SECTOR) + 1) * SECTOR;
            position = next_sector.min(directory.len());
            continue;
        }
        if record_len < 34 || position + record_len > directory.len() {
            return Err("ISO directory contains an invalid record length.".into());
        }

        let record = &directory[position..position + record_len];
        let name_len = record[32] as usize;
        if 33 + name_len > record.len() {
            return Err("ISO directory record name is truncated.".into());
        }
        let raw_name = &record[33..33 + name_len];
        let is_special = raw_name.len() == 1 && raw_name[0] <= 1;
        let flags = record[25];
        let is_directory = flags & 0x02 != 0;
        let is_multi_extent = flags & 0x80 != 0;

        if !is_special {
            if is_multi_extent {
                return Err("Multi-extent ISO files are not supported yet.".into());
            }
            let name = iso_decode_name(raw_name, joliet)?;
            let relative = if parent.is_empty() {
                name
            } else {
                format!("{parent}/{name}")
            };
            safe_relative_name(&relative)?;

            let child_extent = iso_read_u32_le(&record[2..6])?;
            let child_size = iso_read_u32_le(&record[10..14])?;
            let child_start = (child_extent as u64).checked_mul(SECTOR as u64)
                .ok_or_else(|| "ISO file extent address overflowed.".to_owned())?;
            if child_start > image_len || (!is_directory && child_size as u64 > image_len.saturating_sub(child_start)) {
                return Err(format!("ISO member extent is outside the image: {relative}"));
            }

            output.push(IsoEntry {
                name: relative.clone(),
                extent: child_extent,
                size: child_size,
                is_directory,
            });
            if output.len() > MAX_ENTRIES {
                return Err("ISO archive exceeds the entry safety limit.".into());
            }
            if is_directory {
                iso_parse_directory(
                    file,
                    image_len,
                    child_extent,
                    child_size,
                    &relative,
                    joliet,
                    depth + 1,
                    output,
                )?;
            }
        }
        position += record_len;
    }
    Ok(())
}

pub fn extract_iso(path: &str, destination: &str) -> Result<()> {
    const SECTOR: u64 = 2048;
    let image_path = Path::new(path);
    let image_len = fs::metadata(image_path).map_err(io_error)?.len();
    if image_len < 17 * SECTOR {
        return Err("ISO image is too small to contain a volume descriptor.".into());
    }

    let mut file = File::open(image_path).map_err(io_error)?;
    let mut primary: Option<(Vec<u8>, bool)> = None;
    for sector in 16..=255_u64 {
        let offset = sector * SECTOR;
        if offset + SECTOR > image_len {
            break;
        }
        let mut descriptor = vec![0_u8; SECTOR as usize];
        file.seek(SeekFrom::Start(offset)).map_err(io_error)?;
        file.read_exact(&mut descriptor).map_err(io_error)?;

        if &descriptor[1..6] != b"CD001" || descriptor[6] != 1 {
            return Err("ISO volume descriptor signature is invalid.".into());
        }
        if descriptor[0] == 255 {
            break;
        }
        // Prefer a Joliet Supplementary Volume Descriptor where the escape
        // sequence is recognised; otherwise use the Primary Volume Descriptor.
        if descriptor[0] == 2 && descriptor[88..91].starts_with(b"%/") {
            primary = Some((descriptor, true));
            break;
        }
        if descriptor[0] == 1 && primary.is_none() {
            primary = Some((descriptor, false));
        }
    }

    let (descriptor, joliet) = primary.ok_or_else(|| "ISO has no supported primary/Joliet volume descriptor.".to_owned())?;
    let root_record = &descriptor[156..];
    if root_record.len() < 34 || root_record[0] < 34 {
        return Err("ISO root directory record is invalid.".into());
    }
    let root_extent = iso_read_u32_le(&root_record[2..6])?;
    let root_size = iso_read_u32_le(&root_record[10..14])?;

    let mut entries = Vec::new();
    iso_parse_directory(
        &mut file, image_len, root_extent, root_size, "", joliet, 0, &mut entries,
    )?;

    let root = prepare_destination(Path::new(destination))?;
    let mut total_size = 0_u64;
    for entry in entries.iter().filter(|entry| entry.is_directory) {
        let relative = safe_relative_name(&entry.name)?;
        ensure_directory(&root, &relative)?;
    }
    for entry in entries.iter().filter(|entry| !entry.is_directory) {
        total_size = total_size.checked_add(entry.size as u64)
            .ok_or_else(|| "ISO total file size overflowed.".to_owned())?;
        if total_size > MAX_TOTAL_SIZE {
            return Err("ISO image exceeds the extraction size limit.".into());
        }

        let relative = safe_relative_name(&entry.name)?;
        let start = (entry.extent as u64).checked_mul(SECTOR)
            .ok_or_else(|| "ISO file extent address overflowed.".to_owned())?;
        file.seek(SeekFrom::Start(start)).map_err(io_error)?;
        let mut bounded = (&mut file).take(entry.size as u64);
        write_stream_atomically(&root, &relative, &mut bounded, Some(entry.size as u64))?;
    }
    Ok(())
}

pub fn extract_tar(path: &str, destination: &str, compression: u32) -> Result<()> {
    let file = File::open(path).map_err(io_error)?;
    match compression {
        0 => extract_tar_reader(file, destination),
        1 => extract_tar_reader(GzDecoder::new(file), destination),
        2 => {
            let decoder = zstd::stream::read::Decoder::new(file).map_err(io_error)?;
            extract_tar_reader(decoder, destination)
        }
        3 => extract_tar_reader(BzDecoder::new(file), destination),
        4 => extract_tar_reader(XzDecoder::new(file), destination),
        _ => Err("Unknown TAR compression mode.".into()),
    }
}

fn extract_tar_reader<R: Read>(reader: R, destination: &str) -> Result<()> {
    let root = prepare_destination(Path::new(destination))?;
    let mut archive = tar::Archive::new(reader);
    let entries = archive.entries().map_err(io_error)?;
    let mut total_size = 0_u64;
    let mut count = 0_usize;

    for entry_result in entries {
        count += 1;
        if count > MAX_ENTRIES {
            return Err("TAR archive exceeds the entry safety limit.".into());
        }
        let mut entry = entry_result.map_err(io_error)?;
        let mut name = entry.path().map_err(io_error)?.to_string_lossy().replace('\\', "/");
        while name.starts_with("./") {
            name = name[2..].to_owned();
        }
        if name.is_empty() || name == "." {
            continue;
        }
        let relative = safe_relative_name(&name)?;
        let kind = entry.header().entry_type();

        if kind.is_dir() {
            ensure_directory(&root, &relative)?;
            continue;
        }
        if !kind.is_file() {
            return Err(format!("TAR links and special entries are blocked: {name}"));
        }

        let declared = entry.size();
        total_size = total_size.checked_add(declared)
            .ok_or_else(|| "TAR size metadata overflowed.".to_owned())?;
        if total_size > MAX_TOTAL_SIZE {
            return Err("TAR archive exceeds the extraction size limit.".into());
        }
        write_stream_atomically(&root, &relative, &mut entry, Some(declared))?;
    }
    Ok(())
}

pub fn create_bzip2_file(input_path: &str, output_path: &str, level: u32) -> Result<()> {
    if level > 9 {
        return Err("BZIP2 compression level must be between 0 and 9.".into());
    }
    create_stream_compressed_file(input_path, output_path, |output| {
        Ok(BzEncoder::new(output, BzCompression::new(level)))
    }, |encoder| encoder.finish().map_err(io_error))
}

pub fn create_xz_file(input_path: &str, output_path: &str, level: u32) -> Result<()> {
    if level > 9 {
        return Err("XZ compression level must be between 0 and 9.".into());
    }
    create_stream_compressed_file(input_path, output_path, |output| {
        Ok(XzEncoder::new(output, level))
    }, |encoder| encoder.finish().map_err(io_error))
}

fn create_stream_compressed_file<W, F, Finish>(
    input_path: &str,
    output_path: &str,
    create_encoder: F,
    finish_encoder: Finish,
) -> Result<()>
where
    W: Write,
    F: FnOnce(File) -> Result<W>,
    Finish: FnOnce(W) -> Result<File>,
{
    let target = Path::new(output_path);
    let parent = target.parent().ok_or_else(|| "Output file has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let temporary = new_temp_path(parent, "compressed")?;
    let result = (|| -> Result<()> {
        let mut input = File::open(input_path).map_err(io_error)?;
        let output = File::create(&temporary).map_err(io_error)?;
        let mut encoder = create_encoder(output)?;
        io::copy(&mut input, &mut encoder).map_err(io_error)?;
        let output = finish_encoder(encoder)?;
        output.sync_all().map_err(io_error)?;
        commit_archive_file(&temporary, target)
    })();
    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}

pub fn extract_bzip2_file(path: &str, destination: &str) -> Result<()> {
    let input = File::open(path).map_err(io_error)?;
    let output_name = Path::new(path).file_name().unwrap_or_default().to_string_lossy();
    let output_name = output_name.strip_suffix(".bz2").or_else(|| output_name.strip_suffix(".BZ2"))
        .filter(|value| !value.is_empty()).unwrap_or("decompressed");
    let relative = safe_relative_name(output_name)?;
    let root = prepare_destination(Path::new(destination))?;
    let mut decoder = BzDecoder::new(input);
    write_stream_atomically(&root, &relative, &mut decoder, None)?;
    Ok(())
}

pub fn extract_xz_file(path: &str, destination: &str) -> Result<()> {
    let input = File::open(path).map_err(io_error)?;
    let output_name = Path::new(path).file_name().unwrap_or_default().to_string_lossy();
    let output_name = output_name.strip_suffix(".xz").or_else(|| output_name.strip_suffix(".XZ"))
        .filter(|value| !value.is_empty()).unwrap_or("decompressed");
    let relative = safe_relative_name(output_name)?;
    let root = prepare_destination(Path::new(destination))?;
    let mut decoder = XzDecoder::new(input);
    write_stream_atomically(&root, &relative, &mut decoder, None)?;
    Ok(())
}

pub fn extract_gzip_file(path: &str, destination: &str) -> Result<()> {
    let input = File::open(path).map_err(io_error)?;
    let output_name = Path::new(path).file_name().unwrap_or_default().to_string_lossy();
    let output_name = output_name.strip_suffix(".gz").or_else(|| output_name.strip_suffix(".GZ"))
        .filter(|value| !value.is_empty())
        .unwrap_or("decompressed");
    let relative = safe_relative_name(output_name)?;
    let root = prepare_destination(Path::new(destination))?;
    let mut decoder = GzDecoder::new(input);
    write_stream_atomically(&root, &relative, &mut decoder, None)?;
    Ok(())
}

pub fn extract_zstd_file(path: &str, destination: &str) -> Result<()> {
    let input = File::open(path).map_err(io_error)?;
    let output_name = Path::new(path).file_name().unwrap_or_default().to_string_lossy();
    let output_name = output_name.strip_suffix(".zst").or_else(|| output_name.strip_suffix(".ZST"))
        .filter(|value| !value.is_empty())
        .unwrap_or("decompressed");
    let relative = safe_relative_name(output_name)?;
    let root = prepare_destination(Path::new(destination))?;
    let mut decoder = zstd::stream::read::Decoder::new(input).map_err(io_error)?;
    write_stream_atomically(&root, &relative, &mut decoder, None)?;
    Ok(())
}

pub fn verify_zip(path: &str) -> Result<()> {
    let file = File::open(path).map_err(io_error)?;
    let mut archive = ZipArchive::new(file).map_err(io_error)?;
    if archive.len() > MAX_ENTRIES {
        return Err("ZIP archive exceeds the entry safety limit.".into());
    }

    let mut total_size = 0_u64;
    for index in 0..archive.len() {
        let mut entry = archive.by_index(index).map_err(io_error)?;
        if entry.encrypted() {
            return Err("Encrypted ZIP verification is handled by the compatibility engine.".into());
        }
        let expected_crc = entry.crc32();
        let expected_size = entry.size();
        total_size = total_size.checked_add(expected_size)
            .ok_or_else(|| "ZIP size metadata overflowed.".to_owned())?;
        if total_size > MAX_TOTAL_SIZE {
            return Err("ZIP archive exceeds the verification size limit.".into());
        }

        let mut crc = Crc32::new();
        let mut buffer = vec![0_u8; BUFFER_SIZE];
        let mut copied = 0_u64;
        loop {
            let read = entry.read(&mut buffer).map_err(io_error)?;
            if read == 0 { break; }
            copied = copied.checked_add(read as u64)
                .ok_or_else(|| "ZIP entry length overflowed.".to_owned())?;
            if copied > expected_size {
                return Err("ZIP entry expanded beyond its declared size.".into());
            }
            crc.update(&buffer[..read]);
        }
        if copied != expected_size || crc.finalize() != expected_crc {
            let entry_name = entry.name().map_err(io_error)?.into_owned();
            return Err(format!("ZIP CRC/size verification failed: {entry_name}"));
        }
    }
    Ok(())
}

pub fn verify_7z(path: &str) -> Result<()> {
    let staging = std::env::temp_dir().join(format!(
        "nzip-verify-{}-{}",
        std::process::id(),
        TEMP_ID.fetch_add(1, Ordering::Relaxed)
    ));
    fs::create_dir(&staging).map_err(io_error)?;
    let limits = ExtractLimits::new()
        .max_entries(MAX_ENTRIES)
        .max_total_size(MAX_TOTAL_SIZE)
        .max_memory_kb(SEVEN_Z_MEMORY_LIMIT_KB);
    let verify = sevenz_rust2::decompress_file_with_limits(path, &staging, limits)
        .map_err(io_error);
    let cleanup = fs::remove_dir_all(&staging).map_err(io_error);
    verify?;
    cleanup?;
    Ok(())
}

pub fn sha256_file(path: &str) -> Result<String> {
    let mut file = File::open(path).map_err(io_error)?;
    let mut digest = Sha256::new();
    let mut buffer = vec![0_u8; BUFFER_SIZE];
    loop {
        let read = file.read(&mut buffer).map_err(io_error)?;
        if read == 0 { break; }
        digest.update(&buffer[..read]);
    }
    let bytes = digest.finalize();
    let mut output = String::with_capacity(64);
    for byte in bytes {
        use std::fmt::Write as _;
        let _ = write!(&mut output, "{byte:02x}");
    }
    Ok(output)
}

pub fn verify_sha256(path: &str, expected: &str) -> Result<()> {
    let expected = expected.trim();
    if expected.len() != 64 || !expected.bytes().all(|value| value.is_ascii_hexdigit()) {
        return Err("Expected SHA-256 must contain exactly 64 hexadecimal characters.".into());
    }
    let actual = sha256_file(path)?;
    if !actual.eq_ignore_ascii_case(expected) {
        return Err("SHA-256 checksum mismatch.".into());
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;
    use tempfile::tempdir;

    #[test]
    fn zip_create_extract_and_crc_verify_round_trip() {
        let temp = tempdir().unwrap();
        let source = temp.path().join("source");
        fs::create_dir_all(source.join("nested")).unwrap();
        fs::write(source.join("nested/hello.txt"), b"NZip native engine test").unwrap();
        let archive = temp.path().join("test.zip");
        let destination = temp.path().join("out");
        create_zip(
            &[source.join("nested/hello.txt").to_string_lossy().into_owned()],
            archive.to_str().unwrap(),
            Some(source.to_str().unwrap()),
        ).unwrap();
        verify_zip(archive.to_str().unwrap()).unwrap();
        let file = File::open(&archive).unwrap();
        let mut zip = ZipArchive::new(file).unwrap();
        let mut entry = zip.by_name("nested/hello.txt").unwrap();
        let mut output = Vec::new();
        entry.read_to_end(&mut output).unwrap();
        assert_eq!(output, b"NZip native engine test");
        assert!(!destination.exists());
    }

    #[test]
    fn sha256_matches_known_abc_vector() {
        let temp = tempdir().unwrap();
        let file = temp.path().join("abc.txt");
        fs::write(&file, b"abc").unwrap();
        let digest = sha256_file(file.to_str().unwrap()).unwrap();
        assert_eq!(digest, "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
        verify_sha256(file.to_str().unwrap(), &digest).unwrap();
        assert!(verify_sha256(file.to_str().unwrap(), &"0".repeat(64)).is_err());
    }

    #[test]
    fn zstd_single_file_round_trip() {
        let temp = tempdir().unwrap();
        let input = temp.path().join("plain.txt");
        let compressed = temp.path().join("plain.txt.zst");
        let destination = temp.path().join("out");
        fs::write(&input, b"zstd streaming round trip").unwrap();
        let mut source = File::open(&input).unwrap();
        let mut output = File::create(&compressed).unwrap();
        let mut encoder = zstd::stream::write::Encoder::new(&mut output, 3).unwrap();
        io::copy(&mut source, &mut encoder).unwrap();
        encoder.finish().unwrap();
        extract_zstd_file(compressed.to_str().unwrap(), destination.to_str().unwrap()).unwrap();
        assert_eq!(fs::read(destination.join("plain.txt")).unwrap(), b"zstd streaming round trip");
    }

    #[test]
    fn sevenz_native_create_and_extract_round_trip() {
        let temp = tempdir().unwrap();
        let source_dir = temp.path().join("source");
        fs::create_dir_all(source_dir.join("nested")).unwrap();
        fs::write(source_dir.join("nested/data.txt"), b"native 7z round trip").unwrap();
        fs::write(source_dir.join("nested/second.txt"), b"second solid block entry").unwrap();
        let archive = temp.path().join("test.7z");
        let destination = temp.path().join("7z-out");

        create_7z(
            &[
                source_dir.join("nested/data.txt").to_string_lossy().into_owned(),
                source_dir.join("nested/second.txt").to_string_lossy().into_owned(),
            ],
            archive.to_str().unwrap(),
            Some(source_dir.to_str().unwrap()),
        ).unwrap();
        verify_7z(archive.to_str().unwrap()).unwrap();
        extract_7z(archive.to_str().unwrap(), destination.to_str().unwrap()).unwrap();

        assert_eq!(fs::read(destination.join("nested/data.txt")).unwrap(), b"native 7z round trip");
        assert_eq!(fs::read(destination.join("nested/second.txt")).unwrap(), b"second solid block entry");
    }

    #[test]
    fn tar_gzip_native_create_and_extract_round_trip() {
        let temp = tempdir().unwrap();
        let input = temp.path().join("payload.txt");
        let archive = temp.path().join("payload.tar.gz");
        let output = temp.path().join("tar-gz-out");
        fs::write(&input, b"tar gzip create round trip").unwrap();

        create_tar(
            &[input.to_string_lossy().into_owned()],
            archive.to_str().unwrap(),
            None,
            1,
        ).unwrap();
        extract_tar(archive.to_str().unwrap(), output.to_str().unwrap(), 1).unwrap();

        assert_eq!(fs::read(output.join("payload.txt")).unwrap(), b"tar gzip create round trip");
    }

    #[test]
    fn tar_zstd_native_create_and_extract_round_trip() {
        let temp = tempdir().unwrap();
        let input = temp.path().join("payload.txt");
        let archive = temp.path().join("payload.tar.zst");
        let output = temp.path().join("tar-zstd-out");
        fs::write(&input, b"tar zstd create round trip").unwrap();

        create_tar(
            &[input.to_string_lossy().into_owned()],
            archive.to_str().unwrap(),
            None,
            2,
        ).unwrap();
        extract_tar(archive.to_str().unwrap(), output.to_str().unwrap(), 2).unwrap();

        assert_eq!(fs::read(output.join("payload.txt")).unwrap(), b"tar zstd create round trip");
    }

    #[test]
    fn zstd_native_create_and_extract_round_trip() {
        let temp = tempdir().unwrap();
        let input = temp.path().join("payload.txt");
        let compressed = temp.path().join("payload.txt.zst");
        let output = temp.path().join("zstd-out");
        fs::write(&input, b"zstd native write round trip").unwrap();

        create_zstd_file(input.to_str().unwrap(), compressed.to_str().unwrap(), 3).unwrap();
        extract_zstd_file(compressed.to_str().unwrap(), output.to_str().unwrap()).unwrap();

        assert_eq!(fs::read(output.join("payload.txt")).unwrap(), b"zstd native write round trip");
    }

    #[test]
    fn tar_bzip2_and_xz_native_round_trip() {
        let temp = tempdir().unwrap();
        let input = temp.path().join("payload.txt");
        fs::write(&input, b"tar compression round trip").unwrap();

        let bz2 = temp.path().join("payload.tar.bz2");
        let bz2_out = temp.path().join("bz2-out");
        create_tar(&[input.to_string_lossy().into_owned()], bz2.to_str().unwrap(), None, 3).unwrap();
        extract_tar(bz2.to_str().unwrap(), bz2_out.to_str().unwrap(), 3).unwrap();
        assert_eq!(fs::read(bz2_out.join("payload.txt")).unwrap(), b"tar compression round trip");

        let xz = temp.path().join("payload.tar.xz");
        let xz_out = temp.path().join("xz-out");
        create_tar(&[input.to_string_lossy().into_owned()], xz.to_str().unwrap(), None, 4).unwrap();
        extract_tar(xz.to_str().unwrap(), xz_out.to_str().unwrap(), 4).unwrap();
        assert_eq!(fs::read(xz_out.join("payload.txt")).unwrap(), b"tar compression round trip");
    }

    #[test]
    fn standalone_bzip2_and_xz_native_round_trip() {
        let temp = tempdir().unwrap();
        let input = temp.path().join("payload.txt");
        fs::write(&input, b"standalone compressor test").unwrap();

        let bz2 = temp.path().join("payload.txt.bz2");
        let bz_out = temp.path().join("bz-out");
        create_bzip2_file(input.to_str().unwrap(), bz2.to_str().unwrap(), 6).unwrap();
        extract_bzip2_file(bz2.to_str().unwrap(), bz_out.to_str().unwrap()).unwrap();
        assert_eq!(fs::read(bz_out.join("payload.txt")).unwrap(), b"standalone compressor test");

        let xz = temp.path().join("payload.txt.xz");
        let xz_out = temp.path().join("xz-out");
        create_xz_file(input.to_str().unwrap(), xz.to_str().unwrap(), 6).unwrap();
        extract_xz_file(xz.to_str().unwrap(), xz_out.to_str().unwrap()).unwrap();
        assert_eq!(fs::read(xz_out.join("payload.txt")).unwrap(), b"standalone compressor test");
    }

    #[test]
    fn preview_zip_returns_bounded_archive_listing() {
        let temp = tempdir().unwrap();
        let source = temp.path().join("preview.txt");
        let archive = temp.path().join("preview.zip");
        fs::write(&source, b"preview data").unwrap();
        create_zip(
            &[source.to_string_lossy().into_owned()],
            archive.to_str().unwrap(),
            None,
        ).unwrap();
        let text = preview_archive(archive.to_str().unwrap()).unwrap();
        assert!(text.contains("NZip Archive Preview"));
        assert!(text.contains("preview.txt"));
    }

    #[test]
    fn tar_gzip_extracts_common_dot_root_paths() {
        use flate2::Compression;

        let temp = tempdir().unwrap();
        let archive_path = temp.path().join("test.tar.gz");
        let output_path = temp.path().join("tar-out");
        let file = File::create(&archive_path).unwrap();
        let encoder = flate2::write::GzEncoder::new(file, Compression::default());
        let mut builder = tar::Builder::new(encoder);

        let mut header = tar::Header::new_gnu();
        header.set_size(8);
        header.set_mode(0o644);
        header.set_cksum();
        builder.append_data(&mut header, "./folder/a.txt", &b"tar data"[..]).unwrap();
        let encoder = builder.into_inner().unwrap();
        encoder.finish().unwrap();

        extract_tar(archive_path.to_str().unwrap(), output_path.to_str().unwrap(), 1).unwrap();
        assert_eq!(fs::read(output_path.join("folder/a.txt")).unwrap(), b"tar data");
    }
}
