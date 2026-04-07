import { calculateLineTotal, formatMoney, roundMoney } from './money'

describe('money utilities', () => {
  it('rounds half up correctly', () => {
    expect(roundMoney(1.335)).toBe(1.34)
    expect(roundMoney(1.334)).toBe(1.33)
    expect(roundMoney(1.005)).toBe(1.01)
  })

  it('formats currency values', () => {
    expect(formatMoney(1234.5)).toBe('$1,234.50')
    expect(formatMoney(0)).toBe('$0.00')
  })

  it('calculates line totals for weighed items', () => {
    expect(calculateLineTotal(2.99, 1.333)).toBe(3.99)
  })
})
