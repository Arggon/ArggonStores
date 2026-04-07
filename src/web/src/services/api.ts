const baseUrl = '/api'
function getToken(): string | null { return localStorage.getItem('pos_token') }
async function get<T>(url: string): Promise<T> {
  const res = await fetch(`${baseUrl}${url}`, { headers: { Authorization: `Bearer ${getToken()}` } })
  if (res.status === 401 && !url.includes('/auth/login')) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) throw new Error(await res.text())
  return res.json()
}
async function post<T>(url: string, body: unknown): Promise<T> {
  const res = await fetch(`${baseUrl}${url}`, { method: 'POST', headers: { 'Content-Type': 'application/json', Authorization: `Bearer ${getToken()}` }, body: JSON.stringify(body) })
  if (res.status === 401 && !url.includes('/auth/login')) { window.location.href = '/login'; throw new Error('Unauthorized') }
  if (!res.ok) throw new Error(await res.text())
  return res.json()
}
export const apiClient = { get, post }
