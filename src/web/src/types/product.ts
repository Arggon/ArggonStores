import type { UnitType } from './common'

export interface Product {
  id: string
  barcode: string
  name: string
  description?: string | null
  price: number
  unitType: UnitType
  taxRate: number
  stock: number
  category: string
}
