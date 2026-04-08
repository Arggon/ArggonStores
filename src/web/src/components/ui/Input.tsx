import { forwardRef, useId } from 'react';
import type { InputHTMLAttributes } from 'react';

export interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  label?: string;
  error?: string;
}

export const Input = forwardRef<HTMLInputElement, InputProps>(
  ({ label, error, id, className = '', ...props }, ref) => {
    const generatedId = useId();
    const inputId = id || generatedId;

    return (
      <div className={`flex flex-col gap-1 ${className}`}>
        {label && (
          <label htmlFor={inputId} className="text-sm font-medium text-on-surface-variant">
            {label}
          </label>
        )}
        <input
          id={inputId}
          ref={ref}
          className={`
            rounded-xl bg-surface-container-low px-4 py-3 text-lg
            min-h-[44px] font-body transition-all duration-200
            focus:outline-none focus:ring-primary focus:ring-2 focus:border-transparent
            disabled:bg-surface-container disabled:text-on-surface-variant disabled:opacity-60 disabled:cursor-not-allowed
            ${error ? 'ring-2 ring-error focus:ring-error' : ''}
          `}
          {...props}
        />
        {error && <span className="text-sm text-error">{error}</span>}
      </div>
    );
  }
);

Input.displayName = 'Input';
