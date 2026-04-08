import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';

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

  describe('onChange and onCancel', () => {
    it('calls onChange with the right value on each keypress', () => {
      const handleChange = vi.fn();

      render(<NumericKeypad onValue={vi.fn()} onChange={handleChange} />);

      fireEvent.click(screen.getByRole('button', { name: '5' }));
      expect(handleChange).toHaveBeenLastCalledWith('5');

      fireEvent.click(screen.getByRole('button', { name: '1' }));
      expect(handleChange).toHaveBeenLastCalledWith('51');

      fireEvent.click(screen.getByRole('button', { name: '2' }));
      expect(handleChange).toHaveBeenLastCalledWith('512');

      fireEvent.click(screen.getByRole('button', { name: 'Backspace' }));
      expect(handleChange).toHaveBeenLastCalledWith('51');

    });

    it('calls onCancel when Cancel is clicked', () => {
      const handleValue = vi.fn();
      const handleCancel = vi.fn();

      render(<NumericKeypad onValue={handleValue} onCancel={handleCancel} />);

      fireEvent.click(screen.getByRole('button', { name: 'Cancel' }));

      expect(handleCancel).toHaveBeenCalled();
    });
  });

  describe('keyboard input', () => {
    it('enters a digit key into the display', async () => {
      const user = userEvent.setup();

      render(<NumericKeypad onValue={vi.fn()} />);

      await user.keyboard('1');

      expect(screen.getByText('1', { selector: 'div' })).toBeInTheDocument();
    });

    it('enters decimal values from the keyboard', async () => {
      const user = userEvent.setup();

      render(<NumericKeypad onValue={vi.fn()} />);

      await user.keyboard('1.5');

      expect(screen.getByText('1.5', { selector: 'div' })).toBeInTheDocument();
    });

    it('removes the last digit on backspace', async () => {
      const user = userEvent.setup();

      render(<NumericKeypad onValue={vi.fn()} />);

      await user.keyboard('12{Backspace}');

      expect(screen.getByText('1', { selector: 'div' })).toBeInTheDocument();
    });

    it('submits the value on Enter', async () => {
      const user = userEvent.setup();
      const handleValue = vi.fn();

      render(<NumericKeypad onValue={handleValue} />);

      await user.keyboard('42{Enter}');

      expect(handleValue).toHaveBeenCalledWith('42');
    });

    it('cancels on Escape', async () => {
      const user = userEvent.setup();
      const handleCancel = vi.fn();

      render(<NumericKeypad onValue={vi.fn()} onCancel={handleCancel} />);

      await user.keyboard('{Escape}');

      expect(handleCancel).toHaveBeenCalled();
    });

    it('ignores non-numeric keys', async () => {
      const user = userEvent.setup();

      render(<NumericKeypad onValue={vi.fn()} />);

      await user.keyboard('a');

      expect(screen.getByText('0', { selector: 'div' })).toHaveTextContent('0a');
    });

    it('prevents multiple decimals from keyboard input', async () => {
      const user = userEvent.setup();

      render(<NumericKeypad onValue={vi.fn()} />);

      await user.keyboard('1.5.3');

      expect(screen.getByText('1.53', { selector: 'div' })).toBeInTheDocument();
    });
  });
});
