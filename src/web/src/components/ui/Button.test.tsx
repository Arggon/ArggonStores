import { render, screen, fireEvent } from '@testing-library/react';
import { Button } from './Button';

describe('Button', () => {
  it('renders a primary button with bg-primary class by default', () => {
    render(<Button>Click Me</Button>);
    const button = screen.getByRole('button', { name: /click me/i });
    expect(button).toHaveClass('bg-primary');
  });

  it('renders a danger button with bg-secondary class when variant is danger', () => {
    render(<Button variant="danger">Delete</Button>);
    const button = screen.getByRole('button', { name: /delete/i });
    expect(button).toHaveClass('bg-secondary');
  });

  it('renders a gradient button with from-primary class when variant is gradient', () => {
    render(<Button variant="gradient">Confirm</Button>);
    const button = screen.getByRole('button', { name: /confirm/i });
    expect(button).toHaveClass('from-primary');
  });

  it('fires onClick when clicked', () => {
    const handleClick = vi.fn();
    render(<Button onClick={handleClick}>Click Me</Button>);
    const button = screen.getByRole('button', { name: /click me/i });
    fireEvent.click(button);
    expect(handleClick).toHaveBeenCalledTimes(1);
  });

  it('prevents click when disabled', () => {
    const handleClick = vi.fn();
    render(<Button onClick={handleClick} disabled>Disabled</Button>);
    const button = screen.getByRole('button', { name: /disabled/i });
    fireEvent.click(button);
    expect(handleClick).not.toHaveBeenCalled();
    expect(button).toHaveClass('opacity-50', 'cursor-not-allowed', 'pointer-events-none');
    expect(button).toBeDisabled();
  });

  it('shows loading spinner and disables pointer events when loading', () => {
    const handleClick = vi.fn();
    render(<Button onClick={handleClick} loading>Loading...</Button>);
    const button = screen.getByRole('button');
    fireEvent.click(button);
    expect(handleClick).not.toHaveBeenCalled();
    expect(button).toHaveClass('pointer-events-none');
    expect(document.querySelector('svg')).toBeInTheDocument();
  });
});
