import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Eye, EyeOff, Lock, X } from 'lucide-react';

interface PasswordModalProps {
  fileName: string;
  errorMessage: string | null;
  isSubmitting: boolean;
  onSubmit: (password: string) => void;
  onCancel: () => void;
}

export function PasswordModal({
  fileName,
  errorMessage,
  isSubmitting,
  onSubmit,
  onCancel,
}: PasswordModalProps) {
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    inputRef.current?.focus();
  }, []);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') onCancel();
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [onCancel]);

  const handleSubmit = (event: FormEvent) => {
    event.preventDefault();
    if (!password.trim()) return;
    onSubmit(password);
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-[#0F172A]/45 p-4 backdrop-blur-[2px]"
      role="dialog"
      aria-modal="true"
      aria-labelledby="password-modal-title"
    >
      <div className="w-full max-w-md rounded-xl border border-[#E4E7EC] bg-[#FFFFFF] p-6 shadow-xl dark:border-[#2A3546] dark:bg-[#131922]">
        <div className="flex items-start justify-between gap-4">
          <div className="flex items-center gap-3">
            <div className="flex h-9 w-9 items-center justify-center rounded-lg border border-[#E4E7EC] bg-[#F8F9FB] text-[#1E3A5F] dark:border-[#222B38] dark:bg-[#0C1017] dark:text-[#60A5FA]">
              <Lock className="h-4 w-4" aria-hidden="true" />
            </div>
            <div>
              <h2
                id="password-modal-title"
                className="text-base font-semibold text-[#111827] dark:text-[#F3F4F6]"
              >
                Password Required
              </h2>
              <p className="truncate text-xs text-[#525B6B] max-w-[260px] dark:text-[#9CA6B5]">
                {fileName}
              </p>
            </div>
          </div>

          <button
            type="button"
            onClick={onCancel}
            aria-label="Close password dialog"
            className="rounded-md p-1.5 text-[#525B6B] hover:bg-[#F2F4F7] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:bg-[#1C2432] dark:hover:text-[#F3F4F6]"
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        <p className="mt-4 text-sm leading-relaxed text-[#525B6B] dark:text-[#9CA6B5]">
          This archive is encrypted. Enter its password to unlock and browse contents locally. Your password never leaves this browser.
        </p>

        <form onSubmit={handleSubmit} className="mt-5">
          <label
            htmlFor="archive-password-input"
            className="block text-xs font-medium text-[#111827] dark:text-[#F3F4F6]"
          >
            Archive Password
          </label>
          <div className="relative mt-1.5">
            <input
              ref={inputRef}
              id="archive-password-input"
              type={showPassword ? 'text' : 'password'}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              placeholder="Enter password"
              autoComplete="off"
              className="h-10 w-full rounded-md border border-[#CBD5E1] bg-[#FFFFFF] pl-3 pr-10 text-sm text-[#111827] placeholder:text-[#94A3B8] focus:border-[#1E3A5F] focus:outline-none dark:border-[#334155] dark:bg-[#0C1017] dark:text-[#F3F4F6] dark:focus:border-[#60A5FA]"
            />
            <button
              type="button"
              onClick={() => setShowPassword((prev) => !prev)}
              aria-label={showPassword ? 'Hide password' : 'Show password'}
              className="absolute right-2 top-1/2 -translate-y-1/2 rounded p-1 text-[#525B6B] hover:text-[#111827] dark:text-[#9CA6B5] dark:hover:text-[#F3F4F6]"
            >
              {showPassword ? <EyeOff className="h-4 w-4" /> : <Eye className="h-4 w-4" />}
            </button>
          </div>

          {errorMessage && (
            <p role="alert" className="mt-2.5 text-xs font-medium text-[#B91C1C] dark:text-[#FCA5A5]">
              {errorMessage}
            </p>
          )}

          <div className="mt-6 flex items-center justify-end gap-2.5">
            <button
              type="button"
              onClick={onCancel}
              className="inline-flex h-9 items-center justify-center rounded-md border border-[#E4E7EC] px-4 text-sm font-medium text-[#111827] transition-colors hover:bg-[#F2F4F7] dark:border-[#2A3546] dark:text-[#F3F4F6] dark:hover:bg-[#1C2432]"
            >
              Cancel
            </button>
            <button
              type="submit"
              disabled={!password.trim() || isSubmitting}
              className="inline-flex h-9 items-center justify-center rounded-md bg-[#1E3A5F] px-4 text-sm font-medium text-white transition-colors hover:bg-[#162C49] disabled:opacity-50 dark:bg-[#254A78] dark:hover:bg-[#2D5990]"
            >
              {isSubmitting ? 'Unlocking...' : 'Unlock Archive'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
