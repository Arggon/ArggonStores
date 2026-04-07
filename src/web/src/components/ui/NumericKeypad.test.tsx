import { render, screen, fireEvent } from '@testing-library/react';
import { NumericKeypad } from './NumericKeypad';

describe('NumericKeypad', () => {
  it('calls onValue with correct value sequence when Enter is pressed', () => {
    const handleValue = vi.fn();
    render(<NumericKeypad onValue={handleValue} />);

    // Click 1, 2, ., 5
    fireEvent.click(screen.getByRole('button', { name: '1' }));
    fireEvent.click(screen.getByRole('button', { name: '2' }));
    fireEvent.click(screen.getByRole('button', { name: '.' }));
    fireEvent.click(screen.getByRole('button', { name: '5' }));
    
    // Press Enter
    fireEvent.click(screen.getByRole('button', { name: 'Enter' }));
    
    expect(handleValue).toHaveBeenCalledWith('12.5');
  });

  it('removes last character when backspace is clicked', () => {
    const handleValue = vi.fn();
    render(<NumericKeypad onValue={handleValue} />);

    fireEvent.click(screen.getByRole('button', { name: '1' }));
    fireEvent.click(screen.getByRole('button', { name: '2' }));
    fireEvent.click(screen.getByRole('button', { name: 'Backspace' }));
    fireEvent.click(screen.getByRole('button', { name: 'Enter' }));
    
    expect(handleValue).toHaveBeenCalledWith('1');
  });

  it('prevents multiple decimal points', () => {
    const handleValue = vi.fn();
    render(<NumericKeypad onValue={handleValue} />);

    fireEvent.click(screen.getByRole('button', { name: '1' }));
    fireEvent.click(screen.getByRole('button', { name: '.' }));
    fireEvent.click(screen.getByRole('button', { name: '5' }));
    fireEvent.click(screen.getByRole('button', { name: '.' })); // Should be ignored
    fireEvent.click(screen.getByRole('button', { name: '5' }));
    
    fireEvent.click(screen.getByRole('button', { name: 'Enter' }));
    
    expect(handleValue).toHaveBeenCalledWith('1.55');
  });
});
