export interface DashboardStats {
  totalSkuCount: number
  inventoryValue: number
  lowStockCount: number
  outOfStockCount: number
  criticalStockAlerts: CriticalStockAlert[]
  recentMovements: RecentMovement[]
  stockByCategory: CategoryStock[]
  turnoverRate: number
  turnoverRateChange: number
}

export interface CriticalStockAlert {
  productId: string
  name: string
  barcode: string
  currentStock: number
  minStock: number
  categoryName: string
}

export interface RecentMovement {
  id: string
  productName: string
  type: 'Inbound' | 'Outbound'
  quantity: number
  createdAt: string
  userName: string
}

export interface CategoryStock {
  categoryName: string
  totalStock: number
  percentage: number
}
