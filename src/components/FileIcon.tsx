import {
  File,
  FileArchive,
  FileCode2,
  FileImage,
  FileSpreadsheet,
  FileText,
  Film,
  Folder,
} from 'lucide-react';
import type { FileCategory } from '../types/archive';

interface FileIconProps {
  category: FileCategory;
  className?: string;
}

export function FileIcon({ category, className = 'h-4 w-4' }: FileIconProps) {
  switch (category) {
    case 'folder':
      return <Folder className={`${className} text-[#1E3A5F] dark:text-[#60A5FA]`} aria-hidden="true" />;
    case 'document':
      return <FileText className={`${className} text-[#475569] dark:text-[#94A3B8]`} aria-hidden="true" />;
    case 'spreadsheet':
      return <FileSpreadsheet className={`${className} text-[#166534] dark:text-[#4ADE80]`} aria-hidden="true" />;
    case 'image':
      return <FileImage className={`${className} text-[#1D4ED8] dark:text-[#60A5FA]`} aria-hidden="true" />;
    case 'code':
      return <FileCode2 className={`${className} text-[#334155] dark:text-[#CBD5E1]`} aria-hidden="true" />;
    case 'media':
      return <Film className={`${className} text-[#92400E] dark:text-[#FBBF24]`} aria-hidden="true" />;
    case 'archive':
      return <FileArchive className={`${className} text-[#1E3A5F] dark:text-[#93C5FD]`} aria-hidden="true" />;
    default:
      return <File className={`${className} text-[#64748B] dark:text-[#94A3B8]`} aria-hidden="true" />;
  }
}
