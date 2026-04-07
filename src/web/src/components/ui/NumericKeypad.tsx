import { useCallback, useEffect, useState } from 'react';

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

  useEffect(() => {
    setCurrentValue(initialValue);
  }, [initialValue]);

  const handleKeyPress = useCallback((key: string) => {
    setCurrentValue((prev) => {
      let nextValue = prev;

      if (key === 'backspace') {
        nextValue = prev.slice(0, -1);
        onChange?.(nextValue);
        return nextValue;
      }
      if (key === '.') {
        if (prev.includes('.')) return prev; // Only one decimal allowed
        nextValue = prev === '' ? '0.' : `${prev}.`;
        onChange?.(nextValue);
        return nextValue;
      }
      if (prev === '0' && key !== '.') {
        nextValue = key;
        onChange?.(nextValue);
        return nextValue; // Prevent leading zeros
      }
      nextValue = prev + key;
      onChange?.(nextValue);
      return nextValue;
    });
  }, [onChange]);

  const handleEnter = useCallback(() => {
    onValue(currentValue);
  }, [currentValue, onValue]);

  return (
    <div className={`flex flex-col gap-4 max-w-sm w-full ${className}`}>
      <div className="bg-white border border-gray-300 rounded-md p-4 text-right text-3xl min-h-[72px] font-mono break-all flex items-center justify-end shadow-inner text-gray-800">
        {currentValue || '0'}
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



