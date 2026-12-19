import { Archive, FolderOpen, Moon, Plus, Sun } from 'lucide-react';
import type { AppSection } from '../types/archive';

interface TopBarProps {
  activeSection: AppSection;
  onSelectSection: (section: AppSection) => void;
  onPrimaryAction: () => void;
  primaryActionLabel: string;
  theme: 'light' | 'dark';
  onToggleTheme: () => void;
  hasOpenArchive: boolean;
}

export function TopBar({
  activeSection,
  onSelectSection,
  onPrimaryAction,
  primaryActionLabel,
  theme,
  onToggleTheme,
  hasOpenArchive,
}: TopBarProps) {
  return (
    <header className="sticky top-0 z-30 border-b border-[#E4EAF2] bg-white/90 backdrop-blur-xl dark:border-[#263548] dark:bg-[#101824]/92">
      <div className="mx-auto flex h-[68px] max-w-[1480px] items-center justify-between gap-4 px-4 sm:px-6 lg:px-8">
        <button
          type="button"
          onClick={() => onSelectSection('open')}
          aria-label="NZip home"
          className="group flex shrink-0 items-center gap-3 text-left"
        >
          <span className="flex h-10 w-10 items-center justify-center rounded-xl bg-[#315FE8] text-white shadow-[0_5px_16px_rgba(49,95,232,0.22)] transition-transform group-hover:scale-[1.03]">
            <Archive className="h-[19px] w-[19px]" strokeWidth={2.1} />
          </span>
          <span className="block">
            <span className="block text-[15px] font-extrabold leading-none tracking-[0.19em] text-[#152238] dark:text-[#F1F5FB]">
              NZIP
            </span>
            <span className="mt-1 block text-[9px] font-semibold leading-none tracking-[0.17em] text-[#8290A5]">
              ARCHIVE MANAGER
            </span>
          </span>
        </button>

        <nav aria-label="Primary" className="flex items-center gap-1 rounded-xl border border-[#E7ECF3] bg-[#F5F7FA] p-1 dark:border-[#29384D] dark:bg-[#151F2D]">
          <button
            type="button"
            onClick={() => onSelectSection('open')}
            aria-current={activeSection === 'open' ? 'page' : undefined}
            className={`inline-flex h-9 items-center gap-2 rounded-lg px-3 text-xs font-semibold transition-colors sm:px-4 sm:text-sm ${
              activeSection === 'open'
                ? 'bg-white text-[#1B2A42] shadow-sm dark:bg-[#26364C] dark:text-white'
                : 'text-[#718097] hover:text-[#1B2A42] dark:text-[#9BAAC0] dark:hover:text-white'
            }`}
          >
            <FolderOpen className="h-4 w-4" />
            <span>Open</span>
          </button>
          <button
            type="button"
            onClick={() => onSelectSection('create')}
            aria-current={activeSection === 'create' ? 'page' : undefined}
            className={`inline-flex h-9 items-center gap-2 rounded-lg px-3 text-xs font-semibold transition-colors sm:px-4 sm:text-sm ${
              activeSection === 'create'
                ? 'bg-white text-[#1B2A42] shadow-sm dark:bg-[#26364C] dark:text-white'
                : 'text-[#718097] hover:text-[#1B2A42] dark:text-[#9BAAC0] dark:hover:text-white'
            }`}
          >
            <Plus className="h-4 w-4" />
            <span>Create ZIP</span>
          </button>
        </nav>

        <div className="flex shrink-0 items-center gap-2 sm:gap-3">
          {hasOpenArchive && (
            <span className="hidden items-center gap-1.5 rounded-full border border-[#D8E7DF] bg-[#F0F8F3] px-2.5 py-1 text-[10px] font-semibold text-[#39845B] dark:border-[#28543D] dark:bg-[#17291F] dark:text-[#8ACBA6] lg:inline-flex">
              <span className="h-1.5 w-1.5 rounded-full bg-current" />
              Archive open
            </span>
          )}
          <button
            type="button"
            onClick={onToggleTheme}
            aria-label={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
            title={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
            className="inline-flex h-9 w-9 items-center justify-center rounded-xl border border-[#E4EAF2] bg-white text-[#64748B] transition-colors hover:bg-[#F4F6F9] hover:text-[#1B2A42] dark:border-[#29384D] dark:bg-[#151F2D] dark:text-[#A8B5C7] dark:hover:bg-[#202D3F] dark:hover:text-white"
          >
            {theme === 'dark' ? <Sun className="h-4 w-4" /> : <Moon className="h-4 w-4" />}
          </button>
          <button
            type="button"
            onClick={onPrimaryAction}
            className="inline-flex h-9 items-center justify-center gap-2 rounded-xl bg-[#315FE8] px-3.5 text-xs font-semibold text-white shadow-sm transition-colors hover:bg-[#244FCB] sm:px-4 sm:text-sm"
          >
            <FolderOpen className="h-4 w-4" />
            <span>{primaryActionLabel}</span>
          </button>
        </div>
      </div>
    </header>
  );
}
