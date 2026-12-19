import { Moon, Sun } from 'lucide-react';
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
}: TopBarProps) {
  return (
    <header className="sticky top-0 z-30 border-b border-[#E4E7EC] bg-[#FFFFFF]/95 backdrop-blur-sm dark:border-[#222B38] dark:bg-[#131922]/95">
      <div className="mx-auto flex h-16 max-w-[1440px] items-center justify-between gap-4 px-4 sm:gap-8 sm:px-6 lg:px-8">
        {/* Zone 1: Single-element brand wordmark */}
        <button
          type="button"
          onClick={() => onSelectSection('open')}
          className="text-lg font-semibold tracking-tight text-[#111827] transition-opacity hover:opacity-80 whitespace-nowrap shrink-0 dark:text-[#F3F4F6]"
        >
          Folio
        </button>

        {/* Zone 2: Concise single-line navigation links */}
        <nav aria-label="Primary" className="flex items-center gap-5 sm:gap-7">
          <button
            type="button"
            onClick={() => onSelectSection('open')}
            aria-current={activeSection === 'open' ? 'page' : undefined}
            className={`relative py-2 text-sm font-medium transition-colors whitespace-nowrap shrink-0 ${
              activeSection === 'open'
                ? 'text-[#111827] dark:text-[#F3F4F6]'
                : 'text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]'
            }`}
          >
            Open Archive
            {activeSection === 'open' && (
              <span
                aria-hidden="true"
                className="absolute inset-x-0 -bottom-[17px] h-[2px] bg-[#1E3A5F] dark:bg-[#60A5FA]"
              />
            )}
          </button>

          <button
            type="button"
            onClick={() => onSelectSection('create')}
            aria-current={activeSection === 'create' ? 'page' : undefined}
            className={`relative py-2 text-sm font-medium transition-colors whitespace-nowrap shrink-0 ${
              activeSection === 'create'
                ? 'text-[#111827] dark:text-[#F3F4F6]'
                : 'text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]'
            }`}
          >
            Create Archive
            {activeSection === 'create' && (
              <span
                aria-hidden="true"
                className="absolute inset-x-0 -bottom-[17px] h-[2px] bg-[#1E3A5F] dark:bg-[#60A5FA]"
              />
            )}
          </button>
        </nav>

        {/* Zone 3: Single primary action + quiet theme switch */}
        <div className="flex items-center gap-2 shrink-0 sm:gap-3">
          <button
            type="button"
            onClick={onToggleTheme}
            aria-label={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
            title={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
            className="inline-flex h-9 w-9 items-center justify-center rounded-md border border-[#E4E7EC] text-[#525B6B] transition-colors hover:bg-[#F2F4F7] hover:text-[#111827] shrink-0 dark:border-[#222B38] dark:text-[#9CA6B5] dark:hover:bg-[#1C2432] dark:hover:text-[#F3F4F6]"
          >
            {theme === 'dark' ? <Sun className="h-4 w-4" /> : <Moon className="h-4 w-4" />}
          </button>

          <button
            type="button"
            onClick={onPrimaryAction}
            className="hidden h-9 items-center justify-center rounded-md bg-[#1E3A5F] px-4 text-sm font-medium text-white transition-colors hover:bg-[#162C49] whitespace-nowrap shrink-0 sm:inline-flex dark:bg-[#254A78] dark:hover:bg-[#2D5990]"
          >
            {primaryActionLabel}
          </button>
        </div>
      </div>
    </header>
  );
}
