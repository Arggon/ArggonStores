import { forwardRef } from 'react';
import type { ButtonHTMLAttributes } from 'react';
import { LoadingSpinner } from './LoadingSpinner';

export type ButtonVariant = 'primary' | 'secondary' | 'danger' | 'ghost' | 'gradient';
export type ButtonSize = 'sm' | 'md' | 'lg';

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: ButtonVariant;
  size?: ButtonSize;
  loading?: boolean;
}

export const Button = forwardRef<HTMLButtonElement, ButtonProps>(function Button(
  {
    variant = 'primary',
    size = 'md',
    loading = false,
    className = '',
    disabled,
    children,
    ...props
  },
  ref,
) {
  const baseStyles = 'inline-flex items-center justify-center font-medium rounded-xl transition-all duration-200 min-h-[44px] min-w-[44px]';
  
  const sizeStyles = {
    sm: 'px-3 text-sm',
    md: 'px-4 text-base',
    lg: 'px-6 text-lg',
  };

  const variantStyles = {
    primary: 'bg-primary text-on-primary hover:bg-primary-container active:bg-primary-container active:scale-[0.98]',
    secondary: 'bg-surface-container text-on-surface hover:bg-surface-container-high active:bg-surface-container-highest',
    danger: 'bg-secondary text-on-secondary hover:bg-secondary-container active:bg-secondary-container active:scale-[0.98]',
    ghost: 'bg-transparent text-on-surface-variant hover:bg-surface-container-low active:bg-surface-container',
    gradient: 'bg-gradient-to-br from-primary to-primary-container text-on-primary shadow-lg hover:shadow-xl active:scale-[0.98]',
  };

  const disabledStyles = (disabled || loading) ? 'opacity-50 cursor-not-allowed pointer-events-none' : '';

  const classes = `${baseStyles} ${sizeStyles[size]} ${variantStyles[variant]} ${disabledStyles} ${className}`.trim();

  return (
    <button
      ref={ref}
      disabled={disabled || loading}
      className={classes}
      {...props}
    >
      {loading && <LoadingSpinner className="mr-2" />}
      {children}
    </button>
  );
});
