import { render, screen } from '@testing-library/react'
import DonutChart from '../components/dashboard/DonutChart'
import type { DonutChartData } from '../components/dashboard/DonutChart'

const sampleData: DonutChartData[] = [
  { name: 'Beverages', value: 100, percentage: 60, color: '#005bbf' },
  { name: 'Snacks', value: 50, percentage: 30, color: '#b6171e' },
  { name: 'Other', value: 17, percentage: 10, color: '#aaaaaa' },
]

describe('DonutChart', () => {
  it('renders SVG element', () => {
    const { container } = render(<DonutChart data={sampleData} />)
    expect(container.querySelector('svg')).not.toBeNull()
  })

  it('renders correct number of circles: 1 background + 3 segments = 4', () => {
    const { container } = render(<DonutChart data={sampleData} />)
    // 1 background circle + 3 data segments
    expect(container.querySelectorAll('circle').length).toBe(4)
  })

  it('renders legend items with names and percentages', () => {
    const legendData: DonutChartData[] = [
      { name: 'Beverages', value: 100, percentage: 60, color: '#005bbf' },
      { name: 'Snacks', value: 50, percentage: 30, color: '#b6171e' },
    ]
    render(<DonutChart data={legendData} />)

    expect(screen.getByText('Beverages')).toBeInTheDocument()
    expect(screen.getByText('Snacks')).toBeInTheDocument()
    expect(screen.getByText('60%')).toBeInTheDocument()
    expect(screen.getByText('30%')).toBeInTheDocument()
  })

  it('handles empty data gracefully — renders nothing', () => {
    const { container } = render(<DonutChart data={[]} />)
    expect(container.querySelector('svg')).toBeNull()
  })

  it('shows total value in center', () => {
    const data: DonutChartData[] = [
      { name: 'A', value: 100, percentage: 67, color: '#111' },
      { name: 'B', value: 50, percentage: 33, color: '#222' },
    ]
    render(<DonutChart data={data} />)
    // totalValue = 150 — formatValue(150) returns "150"
    expect(screen.getByText('150')).toBeInTheDocument()
  })
})
