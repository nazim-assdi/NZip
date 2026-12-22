use std::{
    fs::{self, File, OpenOptions},
    io::{self, Read, Seek, SeekFrom, Write},
    path::{Path, PathBuf},
    sync::atomic::{AtomicU64, Ordering},
};

use crc32fast::hash as crc32;
use reed_solomon_erasure::galois_8::ReedSolomon;
use sha2::{Digest, Sha256};

const VOLUME_MAGIC: &[u8; 8] = b"NZVOL001";
const RECOVERY_MAGIC: &[u8; 8] = b"NZREC001";
const RECOVERY_SHARD_SIZE: usize = 1024 * 1024;
const RECOVERY_DATA_SHARDS: usize = 8;
const RECOVERY_PARITY_SHARDS: usize = 2;
const COPY_BUFFER: usize = 1024 * 1024;
const MAX_VOLUME_COUNT: u32 = 1_000_000;
const MAX_RECOVERY_STRIPES: u64 = 100_000_000;

static TEMP_COUNTER: AtomicU64 = AtomicU64::new(1);

type Result<T> = std::result::Result<T, String>;

fn io_error(error: impl std::fmt::Display) -> String {
    error.to_string()
}

fn temp_path(parent: &Path, suffix: &str) -> PathBuf {
    let id = TEMP_COUNTER.fetch_add(1, Ordering::Relaxed);
    parent.join(format!(".nzip-{}-{id}.{suffix}.partial", std::process::id()))
}

fn sha256_path(path: &Path) -> Result<String> {
    let mut file = File::open(path).map_err(io_error)?;
    let mut digest = Sha256::new();
    let mut buffer = vec![0_u8; COPY_BUFFER];
    loop {
        let read = file.read(&mut buffer).map_err(io_error)?;
        if read == 0 {
            break;
        }
        digest.update(&buffer[..read]);
    }
    let mut output = String::with_capacity(64);
    for byte in digest.finalize() {
        use std::fmt::Write as _;
        let _ = write!(&mut output, "{byte:02x}");
    }
    Ok(output)
}

fn write_atomic_manifest(path: &Path, data: &[u8]) -> Result<()> {
    let parent = path.parent().ok_or_else(|| "Manifest has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let temporary = temp_path(parent, "manifest");
    let result = (|| -> Result<()> {
        let mut file = OpenOptions::new().write(true).create_new(true).open(&temporary).map_err(io_error)?;
        file.write_all(data).map_err(io_error)?;
        file.flush().map_err(io_error)?;
        file.sync_all().map_err(io_error)?;
        drop(file);

        if path.exists() {
            let metadata = fs::symlink_metadata(path).map_err(io_error)?;
            if metadata.file_type().is_symlink() || !metadata.is_file() {
                return Err("Refusing to replace a manifest link or non-file.".into());
            }
            fs::remove_file(path).map_err(io_error)?;
        }
        fs::rename(&temporary, path).map_err(io_error)?;
        Ok(())
    })();
    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}

fn manifest_path_for_first_volume(first: &Path) -> Result<(PathBuf, PathBuf)> {
    let name = first.file_name().ok_or_else(|| "Volume file name is missing.".to_owned())?
        .to_string_lossy().to_string();
    if !name.ends_with(".001") {
        return Err("Select the first volume ending in .001.".into());
    }
    let base_name = &name[..name.len() - 4];
    let parent = first.parent().ok_or_else(|| "Volume has no parent folder.".to_owned())?;
    Ok((parent.join(format!("{base_name}.nzipvol")), parent.join(base_name)))
}

pub fn split_archive(path: &str, volume_size: u64) -> Result<u32> {
    if volume_size < 1024 * 1024 {
        return Err("Volume size must be at least 1 MiB.".into());
    }
    if volume_size > 64 * 1024 * 1024 * 1024 {
        return Err("Volume size cannot exceed 64 GiB.".into());
    }

    let source_path = Path::new(path);
    let metadata = fs::metadata(source_path).map_err(io_error)?;
    if !metadata.is_file() {
        return Err("Only regular archive files can be split.".into());
    }
    let original_size = metadata.len();
    let count64 = if original_size == 0 {
        1
    } else {
        original_size.saturating_add(volume_size - 1) / volume_size
    };
    if count64 > MAX_VOLUME_COUNT as u64 {
        return Err("Archive would create too many volume parts.".into());
    }
    let count = count64 as u32;
    let digest = sha256_path(source_path)?;
    let original_name = source_path.file_name().unwrap_or_default().to_string_lossy().as_bytes().to_vec();
    if original_name.len() > u16::MAX as usize {
        return Err("Archive file name is too long for a volume manifest.".into());
    }

    let base_name = source_path.file_name().ok_or_else(|| "Archive file name is missing.".to_owned())?
        .to_string_lossy().to_string();
    let parent = source_path.parent().ok_or_else(|| "Archive has no parent folder.".to_owned())?;
    let manifest_path = parent.join(format!("{base_name}.nzipvol"));
    if manifest_path.exists() {
        return Err(format!("Volume manifest already exists: {}", manifest_path.display()));
    }
    for index in 1..=count {
        let part_path = parent.join(format!("{base_name}.{index:03}"));
        if part_path.exists() {
            return Err(format!("Volume part already exists; refusing to overwrite: {}", part_path.display()));
        }
    }

    let mut source = File::open(source_path).map_err(io_error)?;
    let mut buffer = vec![0_u8; COPY_BUFFER];
    let mut created_parts: Vec<PathBuf> = Vec::new();
    let write_parts = (|| -> Result<()> {
        for index in 1..=count {
            let part_name = format!("{base_name}.{index:03}");
            let part_path = parent.join(part_name);
            let temporary = temp_path(parent, "volume");
            let mut output = OpenOptions::new().write(true).create_new(true).open(&temporary).map_err(io_error)?;
            let mut remaining = volume_size.min(original_size.saturating_sub((index as u64 - 1) * volume_size));
            while remaining > 0 {
                let wanted = buffer.len().min(remaining as usize);
                let read = source.read(&mut buffer[..wanted]).map_err(io_error)?;
                if read == 0 {
                    return Err("Source archive ended while writing volume parts.".into());
                }
                output.write_all(&buffer[..read]).map_err(io_error)?;
                remaining -= read as u64;
            }
            output.flush().map_err(io_error)?;
            output.sync_all().map_err(io_error)?;
            drop(output);
            if part_path.exists() {
                return Err(format!("Volume part appeared during split; refusing to overwrite: {}", part_path.display()));
            }
            fs::rename(&temporary, &part_path).map_err(io_error)?;
            created_parts.push(part_path);
        }
        Ok(())
    })();

    if let Err(error) = write_parts {
        for part in created_parts {
            let _ = fs::remove_file(part);
        }
        return Err(error);
    }

    let mut manifest = Vec::with_capacity(8 + 8 + 8 + 4 + 2 + original_name.len() + 64);
    manifest.extend_from_slice(VOLUME_MAGIC);
    manifest.extend_from_slice(&original_size.to_le_bytes());
    manifest.extend_from_slice(&volume_size.to_le_bytes());
    manifest.extend_from_slice(&count.to_le_bytes());
    manifest.extend_from_slice(&(original_name.len() as u16).to_le_bytes());
    manifest.extend_from_slice(&original_name);
    manifest.extend_from_slice(digest.as_bytes());

    if let Err(error) = write_atomic_manifest(&manifest_path, &manifest) {
        for index in 1..=count {
            let _ = fs::remove_file(parent.join(format!("{base_name}.{index:03}")));
        }
        return Err(error);
    }

    Ok(count)
}

pub fn join_archive_volumes(first_part: &str, output_path: &str) -> Result<()> {
    let first = Path::new(first_part);
    let (manifest_path, base_path) = manifest_path_for_first_volume(first)?;
    let output = Path::new(output_path);
    if !manifest_path.is_file() {
        return Err("NZip volume manifest (.nzipvol) is missing.".into());
    }

    let mut manifest = File::open(&manifest_path).map_err(io_error)?;
    let mut magic = [0_u8; 8];
    manifest.read_exact(&mut magic).map_err(io_error)?;
    if &magic != VOLUME_MAGIC {
        return Err("Unrecognized NZip volume manifest.".into());
    }
    let mut u64buf = [0_u8; 8];
    manifest.read_exact(&mut u64buf).map_err(io_error)?;
    let original_size = u64::from_le_bytes(u64buf);
    manifest.read_exact(&mut u64buf).map_err(io_error)?;
    let volume_size = u64::from_le_bytes(u64buf);
    let mut u32buf = [0_u8; 4];
    manifest.read_exact(&mut u32buf).map_err(io_error)?;
    let count = u32::from_le_bytes(u32buf);
    let mut u16buf = [0_u8; 2];
    manifest.read_exact(&mut u16buf).map_err(io_error)?;
    let name_len = u16::from_le_bytes(u16buf) as usize;
    if count == 0 || count > MAX_VOLUME_COUNT || volume_size < 1024 * 1024 {
        return Err("Invalid volume manifest limits.".into());
    }
    let expected_count = if original_size == 0 { 1 } else { original_size.saturating_add(volume_size - 1) / volume_size };
    if expected_count != count as u64 {
        return Err("Volume manifest count does not match the declared archive size.".into());
    }

    let mut original_name = vec![0_u8; name_len];
    manifest.read_exact(&mut original_name).map_err(io_error)?;
    let _original_name = String::from_utf8(original_name).map_err(io_error)?;
    let mut expected_hash = [0_u8; 64];
    manifest.read_exact(&mut expected_hash).map_err(io_error)?;
    if !expected_hash.iter().all(|value| value.is_ascii_hexdigit()) {
        return Err("Volume manifest contains an invalid SHA-256 digest.".into());
    }

    let parent = first.parent().ok_or_else(|| "Volume has no parent folder.".to_owned())?;
    let output_parent = output.parent().ok_or_else(|| "Joined archive has no parent folder.".to_owned())?;
    fs::create_dir_all(output_parent).map_err(io_error)?;
    if output.exists() {
        return Err(format!("Joined archive output already exists; refusing to overwrite: {}", output.display()));
    }
    let temporary = temp_path(output_parent, "join");
    let result = (|| -> Result<()> {
        let mut combined = OpenOptions::new().write(true).create_new(true).open(&temporary).map_err(io_error)?;
        let mut buffer = vec![0_u8; COPY_BUFFER];
        let mut written = 0_u64;

        for index in 1..=count {
            let part = parent.join(format!(
                "{}.{index:03}",
                base_path.file_name().unwrap_or_default().to_string_lossy()
            ));
            let mut input = File::open(&part)
                .map_err(|_| format!("Missing volume part: {}", part.display()))?;
            loop {
                let read = input.read(&mut buffer).map_err(io_error)?;
                if read == 0 {
                    break;
                }
                written = written.checked_add(read as u64)
                    .ok_or_else(|| "Joined archive size overflowed.".to_owned())?;
                if written > original_size {
                    return Err("Volume parts contain more bytes than the manifest declares.".into());
                }
                combined.write_all(&buffer[..read]).map_err(io_error)?;
            }
        }
        combined.flush().map_err(io_error)?;
        combined.sync_all().map_err(io_error)?;
        drop(combined);

        if written != original_size {
            return Err(format!("Joined archive size mismatch: expected {original_size}, got {written}."));
        }
        let actual_hash = sha256_path(&temporary)?;
        if !actual_hash.eq_ignore_ascii_case(std::str::from_utf8(&expected_hash).map_err(io_error)?) {
            return Err("Joined archive SHA-256 does not match the volume manifest.".into());
        }

        if output.exists() {
            let metadata = fs::symlink_metadata(output).map_err(io_error)?;
            if metadata.file_type().is_symlink() || !metadata.is_file() {
                return Err("Refusing to overwrite an output link or non-file.".into());
            }
            fs::remove_file(output).map_err(io_error)?;
        }
        fs::rename(&temporary, output).map_err(io_error)?;
        Ok(())
    })();
    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}

pub fn create_recovery_file(archive_path: &str, recovery_path: &str) -> Result<()> {
    let source_path = Path::new(archive_path);
    let metadata = fs::metadata(source_path).map_err(io_error)?;
    if !metadata.is_file() {
        return Err("Recovery records can only be created for regular files.".into());
    }
    let file_len = metadata.len();
    let shard_size = RECOVERY_SHARD_SIZE as u64;
    let stripe_capacity = (RECOVERY_DATA_SHARDS as u64) * shard_size;
    let stripe_count = if file_len == 0 { 0 } else { file_len.saturating_add(stripe_capacity - 1) / stripe_capacity };
    if stripe_count > MAX_RECOVERY_STRIPES {
        return Err("Archive is too large for the recovery sidecar limit.".into());
    }

    let target = Path::new(recovery_path);
    let parent = target.parent().ok_or_else(|| "Recovery file has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    if target.exists() {
        return Err(format!("Recovery file already exists; refusing to overwrite: {}", target.display()));
    }
    let temporary = temp_path(parent, "recovery");
    let result = (|| -> Result<()> {
        let mut source = File::open(source_path).map_err(io_error)?;
        let mut output = OpenOptions::new().write(true).create_new(true).open(&temporary).map_err(io_error)?;
        output.write_all(RECOVERY_MAGIC).map_err(io_error)?;
        output.write_all(&file_len.to_le_bytes()).map_err(io_error)?;
        output.write_all(&(RECOVERY_SHARD_SIZE as u32).to_le_bytes()).map_err(io_error)?;
        output.write_all(&(RECOVERY_DATA_SHARDS as u8).to_le_bytes()).map_err(io_error)?;
        output.write_all(&(RECOVERY_PARITY_SHARDS as u8).to_le_bytes()).map_err(io_error)?;
        output.write_all(&stripe_count.to_le_bytes()).map_err(io_error)?;

        let rs = ReedSolomon::new(RECOVERY_DATA_SHARDS, RECOVERY_PARITY_SHARDS).map_err(io_error)?;
        let mut buffer = vec![0_u8; RECOVERY_SHARD_SIZE];
        for stripe in 0..stripe_count {
            let mut shards = Vec::with_capacity(RECOVERY_DATA_SHARDS + RECOVERY_PARITY_SHARDS);
            for shard_index in 0..RECOVERY_DATA_SHARDS {
                buffer.fill(0);
                let offset = stripe * stripe_capacity + shard_index as u64 * shard_size;
                let valid_len = file_len.saturating_sub(offset).min(shard_size) as usize;
                if valid_len > 0 {
                    source.read_exact(&mut buffer[..valid_len]).map_err(io_error)?;
                }
                shards.push(buffer.clone());
            }
            shards.extend((0..RECOVERY_PARITY_SHARDS).map(|_| vec![0_u8; RECOVERY_SHARD_SIZE]));
            rs.encode(&mut shards).map_err(io_error)?;

            for shard in &shards {
                output.write_all(&crc32(shard).to_le_bytes()).map_err(io_error)?;
            }
            for parity in shards.iter().skip(RECOVERY_DATA_SHARDS) {
                output.write_all(parity).map_err(io_error)?;
            }
        }

        output.flush().map_err(io_error)?;
        output.sync_all().map_err(io_error)?;
        drop(output);
        if target.exists() {
            let metadata = fs::symlink_metadata(target).map_err(io_error)?;
            if metadata.file_type().is_symlink() || !metadata.is_file() {
                return Err("Refusing to overwrite a recovery-file link or non-file.".into());
            }
            fs::remove_file(target).map_err(io_error)?;
        }
        fs::rename(&temporary, target).map_err(io_error)?;
        Ok(())
    })();
    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}

pub fn repair_archive(source_path: &str, recovery_path: &str, output_path: &str) -> Result<()> {
    let source = Path::new(source_path);
    let recovery = Path::new(recovery_path);
    let output = Path::new(output_path);
    if source == output || recovery == output || output.exists() {
        return Err("Repair output must be a new file path that does not already exist.".into());
    }

    let mut record = File::open(recovery).map_err(io_error)?;
    let mut magic = [0_u8; 8];
    record.read_exact(&mut magic).map_err(io_error)?;
    if &magic != RECOVERY_MAGIC {
        return Err("Unrecognized NZip recovery sidecar.".into());
    }
    let mut eight = [0_u8; 8];
    record.read_exact(&mut eight).map_err(io_error)?;
    let file_len = u64::from_le_bytes(eight);
    let mut four = [0_u8; 4];
    record.read_exact(&mut four).map_err(io_error)?;
    let shard_size = u32::from_le_bytes(four) as usize;
    let mut one = [0_u8; 1];
    record.read_exact(&mut one).map_err(io_error)?;
    let data_shards = one[0] as usize;
    record.read_exact(&mut one).map_err(io_error)?;
    let parity_shards = one[0] as usize;
    record.read_exact(&mut eight).map_err(io_error)?;
    let stripe_count = u64::from_le_bytes(eight);

    if shard_size != RECOVERY_SHARD_SIZE ||
        data_shards != RECOVERY_DATA_SHARDS ||
        parity_shards != RECOVERY_PARITY_SHARDS ||
        stripe_count > MAX_RECOVERY_STRIPES
    {
        return Err("Unsupported or invalid recovery sidecar parameters.".into());
    }
    let expected_stripes = if file_len == 0 { 0 } else {
        file_len.saturating_add((shard_size * data_shards) as u64 - 1) /
            (shard_size * data_shards) as u64
    };
    if stripe_count != expected_stripes {
        return Err("Recovery sidecar stripe count does not match the original size.".into());
    }

    let parent = output.parent().ok_or_else(|| "Repair output has no parent folder.".to_owned())?;
    fs::create_dir_all(parent).map_err(io_error)?;
    let temporary = temp_path(parent, "repair");
    let result = (|| -> Result<()> {
        let mut input = File::open(source).map_err(io_error)?;
        let mut repaired = OpenOptions::new().write(true).create_new(true).open(&temporary).map_err(io_error)?;
        let rs = ReedSolomon::new(data_shards, parity_shards).map_err(io_error)?;
        let shard_size_u64 = shard_size as u64;
        let stripe_capacity = (data_shards as u64) * shard_size_u64;
        let mut stored_crc = vec![0_u32; data_shards + parity_shards];

        for stripe in 0..stripe_count {
            for expected in stored_crc.iter_mut() {
                record.read_exact(&mut four).map_err(io_error)?;
                *expected = u32::from_le_bytes(four);
            }

            let mut shards: Vec<Option<Vec<u8>>> = Vec::with_capacity(data_shards + parity_shards);
            for index in 0..data_shards {
                let offset = stripe * stripe_capacity + index as u64 * shard_size_u64;
                let valid_len = file_len.saturating_sub(offset).min(shard_size_u64) as usize;
                let mut shard = vec![0_u8; shard_size];
                if valid_len == 0 {
                    shards.push(Some(shard));
                    continue;
                }

                input.seek(SeekFrom::Start(offset)).map_err(io_error)?;
                input.read_exact(&mut shard[..valid_len]).map_err(io_error)?;
                if crc32(&shard) == stored_crc[index] {
                    shards.push(Some(shard));
                } else {
                    shards.push(None);
                }
            }

            for parity_index in 0..parity_shards {
                let mut parity = vec![0_u8; shard_size];
                record.read_exact(&mut parity).map_err(io_error)?;
                if crc32(&parity) == stored_crc[data_shards + parity_index] {
                    shards.push(Some(parity));
                } else {
                    shards.push(None);
                }
            }

            rs.reconstruct(&mut shards).map_err(|_| {
                format!("Stripe {stripe} has more damaged shards than the recovery record can repair.")
            })?;

            for index in 0..data_shards {
                let offset = stripe * stripe_capacity + index as u64 * shard_size_u64;
                let valid_len = file_len.saturating_sub(offset).min(shard_size_u64) as usize;
                if valid_len == 0 {
                    continue;
                }
                let shard = shards[index].as_ref().ok_or_else(|| "Reed-Solomon reconstruction left a missing data shard.".to_owned())?;
                if crc32(shard) != stored_crc[index] {
                    return Err(format!("Reconstructed shard checksum mismatch in stripe {stripe}."));
                }
                repaired.write_all(&shard[..valid_len]).map_err(io_error)?;
            }
        }

        repaired.flush().map_err(io_error)?;
        repaired.sync_all().map_err(io_error)?;
        drop(repaired);
        if fs::metadata(&temporary).map_err(io_error)?.len() != file_len {
            return Err("Repaired archive size does not match the original file size.".into());
        }
        if output.exists() {
            let metadata = fs::symlink_metadata(output).map_err(io_error)?;
            if metadata.file_type().is_symlink() || !metadata.is_file() {
                return Err("Refusing to overwrite a repair output link or non-file.".into());
            }
            fs::remove_file(output).map_err(io_error)?;
        }
        fs::rename(&temporary, output).map_err(io_error)?;
        Ok(())
    })();

    if result.is_err() {
        let _ = fs::remove_file(&temporary);
    }
    result
}


#[cfg(test)]
mod tests {
    use super::*;
    use tempfile::tempdir;

    #[test]
    fn split_and_join_volume_round_trip() {
        let temp = tempdir().unwrap();
        let archive = temp.path().join("sample.zip");
        let joined = temp.path().join("joined.zip");
        let content: Vec<u8> = (0..(3 * 1024 * 1024 + 123)).map(|index| (index % 251) as u8).collect();
        fs::write(&archive, &content).unwrap();

        let count = split_archive(archive.to_str().unwrap(), 1024 * 1024).unwrap();
        assert_eq!(count, 4);
        let first = temp.path().join("sample.zip.001");
        join_archive_volumes(first.to_str().unwrap(), joined.to_str().unwrap()).unwrap();
        assert_eq!(fs::read(&joined).unwrap(), content);
    }

    #[test]
    fn recovery_sidecar_repairs_two_damaged_shards() {
        let temp = tempdir().unwrap();
        let original = temp.path().join("sample.zip");
        let damaged = temp.path().join("damaged.zip");
        let recovery = temp.path().join("sample.zip.nziprec");
        let repaired = temp.path().join("repaired.zip");

        let content: Vec<u8> = (0..(5 * 1024 * 1024 + 777)).map(|index| ((index * 17) % 251) as u8).collect();
        fs::write(&original, &content).unwrap();
        create_recovery_file(original.to_str().unwrap(), recovery.to_str().unwrap()).unwrap();
        fs::copy(&original, &damaged).unwrap();

        {
            let mut file = OpenOptions::new().read(true).write(true).open(&damaged).unwrap();
            file.seek(SeekFrom::Start(111)).unwrap();
            file.write_all(b"corrupted one").unwrap();
            file.seek(SeekFrom::Start(2 * RECOVERY_SHARD_SIZE as u64 + 513)).unwrap();
            file.write_all(b"corrupted two").unwrap();
            file.sync_all().unwrap();
        }

        repair_archive(damaged.to_str().unwrap(), recovery.to_str().unwrap(), repaired.to_str().unwrap()).unwrap();
        assert_eq!(fs::read(&repaired).unwrap(), content);
    }
}
