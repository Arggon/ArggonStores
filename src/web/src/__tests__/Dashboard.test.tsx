// @vitest-environment jsdom
import { describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import Dashboard from '../pages/Dashboard'
import type { DashboardStats } from '../types/dashboard'

const { mockNavigate } = vi.hoisted(() => ({
  mockNavigate: vi.fn(),
}))

vi.mock('react-router-dom', async () => {
  const actual = await vi.importActual<typeof import('react-router-dom')>('react-router-dom')
  return {
    ...actual,
    useNavigate: () => mockNavigate,
  }
})

vi.mock('../hooks/useDashboardStats')

import { useDashboardStats } from '../hooks/useDashboardStats'

const mockStats: DashboardStats = {
  totalSkuCount: 42,
  inventoryValue: 15000,
  lowStockCount: 3,
  outOfStockCount: 1,
  criticalStockAlerts: [
    { productId: 'prod-1', name: 'Apple Juice', barcode: 'AJ001', currentStock: 2, minStock: 10, categoryName: 'Beverages' },
  ],
  recentMovements: [
    { id: 'mov-1', productName: 'Milk', type: 'Inbound' as const, quantity: 50, createdAt: new Date().toISOString(), userName: 'John' },
    { id: 'mov-2', productName: 'Bread', type: 'Outbound' as const, quantity: 5, createdAt: new Date().toISOString(), userName: 'Jane' },
  ],
  stockByCategory: [
    { categoryName: 'Beverages', totalStock: 100, percentage: 60 },
    { categoryName: 'Snacks', totalStock: 50, percentage: 30 },
    { categoryName: 'Other', totalStock: 17, percentage: 10 },
  ],
  turnoverRate: 4.2,
  turnoverRateChange: 0.5,
}

function mockSuccess(overrides?: Partial<DashboardStats>) {
  vi.mocked(useDashboardStats).mockReturnValue({
    data: { ...mockStats, ...overrides },
    isLoading: false,
    isError: false,
    refetch: vi.fn(),
  } as unknown as ReturnType<typeof useDashboardStats>)
}

describe('Dashboard', () => {
  it('renders loading state', () => {
    vi.mocked(useDashboardStats).mockReturnValue({
      data: undefined,
      isLoading: true,
      isError: false,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useDashboardStats>)

    render(<MemoryRouter><Dashboard /></MemoryRouter>)
    expect(screen.getByText('Cargando panel...')).toBeInTheDocument()
  })

  it('renders error state with retry button', () => {
    vi.mocked(useDashboardStats).mockReturnValue({
      data: undefined,
      isLoading: false,
      isError: true,
      refetch: vi.fn(),
    } as unknown as ReturnType<typeof useDashboardStats>)

    render(<MemoryRouter><Dashboard /></MemoryRouter>)
    expect(screen.getByText('Error al cargar datos del panel')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reintentar' })).toBeInTheDocument()
  })

  it('renders KPI cards with correct values', () => {
    mockSuccess()
    render(<MemoryRouter><Dashboard /></MemoryRouter>)

    expect(screen.getByText('42')).toBeInTheDocument()
    // inventoryValue 15000 formatted as money — check for partial match
    expect(screen.getByText(/15[,.]?000|15k|\$15/i)).toBeInTheDocument()
    expect(screen.getByText('3')).toBeInTheDocument()
    expect(screen.getByText('1')).toBeInTheDocument()
  })

  it('renders critical stock alert', () => {
    mockSuccess()
    render(<MemoryRouter><Dashboard /></MemoryRouter>)

    expect(screen.getByText('Apple Juice')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Reabastecer' })).toBeInTheDocument()
  })

  it('restock button navigates to the stock edit URL', () => {
    mockSuccess()
    mockNavigate.mockClear()

    render(
      <MemoryRouter initialEntries={['/']}>
        <Dashboard />
      </MemoryRouter>
    )

    fireEvent.click(screen.getByRole('button', { name: 'Reabastecer' }))

    expect(mockNavigate).toHaveBeenCalledWith('/inventory/products?stock=prod-1')
  })

  it('filter tabs work — Stock-Out shows only outbound, Stock-In shows only inbound', () => {
    mockSuccess()
    render(<MemoryRouter><Dashboard /></MemoryRouter>)

    // Both visible initially
    expect(screen.getByText('Milk')).toBeInTheDocument()
    expect(screen.getByText('Bread')).toBeInTheDocument()

    // Click Stock-Out
    fireEvent.click(screen.getByRole('button', { name: 'Salida' }))
    expect(screen.queryByText('Milk')).not.toBeInTheDocument()
    expect(screen.getByText('Bread')).toBeInTheDocument()

    // Click Stock-In
    fireEvent.click(screen.getByRole('button', { name: 'Entrada' }))
    expect(screen.getByText('Milk')).toBeInTheDocument()
    expect(screen.queryByText('Bread')).not.toBeInTheDocument()
  })

  it('shows empty state when no critical stock alerts', () => {
    mockSuccess({ criticalStockAlerts: [] })
    render(<MemoryRouter><Dashboard /></MemoryRouter>)

    expect(screen.getByText('Sin alertas de stock crítico')).toBeInTheDocument()
  })

  it('renders turnover rate', () => {
    mockSuccess()
    render(<MemoryRouter><Dashboard /></MemoryRouter>)

    expect(screen.getByText('4.2x')).toBeInTheDocument()
  })
})
