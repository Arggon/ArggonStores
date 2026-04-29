import { useEffect, useState } from 'react';

export type ToastType = 'success' | 'error' | 'info';

export interface ToastProps {
  message: string;
  type?: ToastType;
  onClose: () => void;
  duration?: number;
  id?: string;
}

export function Toast({ message, type = 'info', onClose, duration = 3000, id }: ToastProps) {
  const [isVisible, setIsVisible] = useState(true);

  useEffect(() => {
    const timer = setTimeout(() => {
      setIsVisible(false);
      onClose();
    }, duration);

    return () => clearTimeout(timer);
  }, [onClose, duration]);

  if (!isVisible) return null;

  const typeStyles = {
    success: 'bg-green-100 text-green-800 border-green-300',
    error: 'bg-red-100 text-red-800 border-red-300',
    info: 'bg-blue-100 text-blue-800 border-blue-300',
  };

  return (
    <div id={id} className="fixed top-4 right-4 z-50 transition-opacity duration-300">
      <div className={`flex items-center gap-3 p-4 pr-6 rounded shadow-lg border ${typeStyles[type]}`}>
        <span>{message}</span>
        <button
          type="button"
          onClick={() => {
            setIsVisible(false);
            onClose();
          }}
          className="ml-auto text-current hover:opacity-75 focus:outline-none"
          aria-label="Cerrar"
        >
          ✕
        </button>
      </div>
    </div>
  );
}
