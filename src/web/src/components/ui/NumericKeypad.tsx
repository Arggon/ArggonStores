import { useCallback, useEffect, useRef, useState } from 'react';

import { Button } from './Button';

export interface NumericKeypadProps {
  onValue: (value: string) => void;
  onChange?: (value: string) => void;
  onCancel?: () => void;
  className?: string;
  initialValue?: string;
}

export function NumericKeypad({ onValue, onChange, onCancel, className = '', initialValue = '' }: NumericKeypadProps) {
  const [currentValue, setCurrentValue] = useState(initialValue);
  const containerRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    setCurrentValue(initialValue);
  }, [initialValue]);

  useEffect(() => {
    containerRef.current?.focus();
  }, []);

  const handleKeyPress = useCallback((key: string) => {
    const nextValue = (() => {
      if (key === 'backspace') return currentValue.slice(0, -1);
      if (key === '.') {
        if (currentValue.includes('.')) return currentValue; // Only one decimal allowed
        return currentValue === '' ? '0.' : `${currentValue}.`;
      }
      if (currentValue === '0' && key !== '.') {
        return key; // Prevent leading zeros
      }
      return currentValue + key;
    })();

    setCurrentValue(nextValue);
    onChange?.(nextValue);
  }, [currentValue, onChange]);

  const handleEnter = useCallback(() => {
    onValue(currentValue);
  }, [currentValue, onValue]);

  const handleKeyDown = useCallback((e: React.KeyboardEvent<HTMLDivElement>) => {
    if (e.key >= '0' && e.key <= '9') {
      e.preventDefault();
      handleKeyPress(e.key);
    } else if (e.key === '.') {
      e.preventDefault();
      handleKeyPress('.');
    } else if (e.key === 'Backspace') {
      e.preventDefault();
      handleKeyPress('backspace');
    } else if (e.key === 'Enter') {
      e.preventDefault();
      handleEnter();
    } else if (e.key === 'Escape') {
      e.preventDefault();
      onCancel?.();
    }
  }, [handleKeyPress, handleEnter, onCancel]);

  return (
    <div
      ref={containerRef}
      tabIndex={0}
      onKeyDown={handleKeyDown}
      className={`flex flex-col gap-4 max-w-sm w-full outline-none focus-visible:ring-2 focus-visible:ring-blue-500 ${className}`}
    >
      <div className={`bg-white border border-gray-300 rounded-md p-4 text-right text-3xl min-h-[72px] font-mono break-all flex items-center justify-end shadow-inner text-gray-800 ${currentValue === '' ? "before:content-['0']" : ''}`}>
        {currentValue}
      </div>

      <div className="grid grid-cols-3 gap-2">
        {['1', '2', '3', '4', '5', '6', '7', '8', '9'].map((num) => (
          <Button
            key={num}
            variant="secondary"
            onClick={() => handleKeyPress(num)}
            className="min-h-[64px] text-2xl font-semibold"
          >
            {num}
          </Button>
        ))}
        <Button
          variant="secondary"
          onClick={() => handleKeyPress('.')}
          className="min-h-[64px] text-2xl font-semibold"
        >
          .
        </Button>
        <Button
          variant="secondary"
          onClick={() => handleKeyPress('0')}
          aria-label="0"
          className="min-h-[64px] text-2xl font-semibold"
        >
          0
        </Button>
        <Button
          variant="secondary"
          onClick={() => handleKeyPress('backspace')}
          className="min-h-[64px] text-2xl font-semibold"
          aria-label="Backspace"
        >
          ⌫
        </Button>
      </div>

      <div className="grid grid-cols-2 gap-2">
        <Button
          variant="danger"
          onClick={onCancel}
          className="min-h-[64px] text-xl font-medium"
        >
          Cancel
        </Button>
        <Button
          variant="primary"
          onClick={handleEnter}
          className="min-h-[64px] text-xl font-medium"
        >
          Enter
        </Button>
      </div>
    </div>
  );
}



