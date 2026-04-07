const baseUrl = '/api'

export class ApiError extends Error {
  status: number

  constructor(status: number, message: string) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

function getToken(): string | null { return localStorage.getItem('pos_token') }
async function get<T>(url: string): Promise<T> {
  const res = await fetch(`${baseUrl}${url}`, { headers: { Authorization: `Bearer ${getToken()}` } })
  if (res.status === 401 && !url.includes('/auth/login')) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) throw new ApiError(res.status, await res.text())
  return res.json()
}
async function post<T>(url: string, body: unknown): Promise<T> {
  const res = await fetch(`${baseUrl}${url}`, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${getToken()}` }, body: JSON.stringify(body) })
  if (res.status === 401 && !url.includes('/auth/login')) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) throw new ApiError(res.status, await res.text())
  return res.json()
}
export const apiClient = { get, post }
