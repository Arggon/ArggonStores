import { beforeEach, describe, expect, it, vi } from 'vitest'

type MockResponse = {
  ok: boolean
  status: number
  json: () => Promise<unknown>
  text: () => Promise<string>
}

const fetchMock = vi.fn()
const localStorageMock = (() => {
  let store: Record<string, string> = {}

  return {
    getItem: vi.fn((key: string) => store[key] ?? null),
    setItem: vi.fn((key: string, value: string) => {
      store[key] = value
    }),
    removeItem: vi.fn((key: string) => {
      delete store[key]
    }),
    clear: vi.fn(() => {
      store = {}
    }),
  }
})()

function mockResponse(status: number, body: unknown, ok = status >= 200 && status < 300): MockResponse {
  return {
    ok,
    status,
    json: vi.fn(async () => body),
    text: vi.fn(async () => (typeof body === 'string' ? body : JSON.stringify(body))),
  }
}

describe('api service', () => {
  beforeEach(() => {
    vi.resetModules()
    vi.clearAllMocks()
    localStorageMock.clear()
    fetchMock.mockReset()
    vi.stubGlobal('fetch', fetchMock)
    vi.stubGlobal('localStorage', localStorageMock)
    Object.defineProperty(window, 'location', {
      value: { href: 'http://localhost/' },
      writable: true,
    })
  })

  it('injects auth token and transforms GET responses', async () => {
    localStorageMock.setItem('pos_token', 'token-123')
    fetchMock.mockResolvedValueOnce(mockResponse(200, { id: 'store-1' }))

    const { apiClient } = await import('./api')

    const result = await apiClient.get<{ id: string }>('/stores')

    expect(result).toEqual({ id: 'store-1' })
    expect(fetchMock).toHaveBeenCalledWith('/api/stores', {
      method: 'GET',
      headers: { Authorization: 'Bearer token-123' },
    })
  })

  it('stringifies POST bodies and preserves json content type', async () => {
    fetchMock.mockResolvedValueOnce(mockResponse(200, { ok: true }))

    const { apiClient } = await import('./api')

    const payload = { name: 'Store', active: true }
    const result = await apiClient.post<{ ok: boolean }>('/stores', payload)

    expect(result).toEqual({ ok: true })
    expect(fetchMock).toHaveBeenCalledWith('/api/stores', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(payload),
    })
  })

  it('supports PUT and DELETE requests', async () => {
    fetchMock
      .mockResolvedValueOnce(mockResponse(200, { updated: true }))
      .mockResolvedValueOnce(mockResponse(204, ''))

    const { apiClient } = await import('./api')

    await expect(apiClient.put('/stores/1', { name: 'Updated' })).resolves.toEqual({ updated: true })
    await expect(apiClient.del('/stores/1')).resolves.toBeUndefined()

    expect(fetchMock).toHaveBeenNthCalledWith(1, '/api/stores/1', {
      method: 'PUT',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ name: 'Updated' }),
    })
    expect(fetchMock).toHaveBeenNthCalledWith(2, '/api/stores/1', {
      method: 'DELETE',
      headers: {},
    })
  })

  it('redirects unauthorized requests to login', async () => {
    fetchMock.mockResolvedValueOnce(mockResponse(401, 'Unauthorized', false))

    const { apiClient } = await import('./api')

    await expect(apiClient.get('/protected')).rejects.toThrow('Unauthorized')
    expect(window.location.href).toBe('/login')
  })

  it('throws ApiError for non-ok responses with status and body text', async () => {
    fetchMock.mockResolvedValueOnce(mockResponse(500, 'Server blew up', false))

    const { apiClient, ApiError } = await import('./api')

    await expect(apiClient.get('/broken')).rejects.toMatchObject({
      status: 500,
      message: 'Server blew up',
      name: 'ApiError',
    })
    expect(ApiError).toBeDefined()
  })

  it('registerStore uses the public client without auth headers or redirect', async () => {
    fetchMock.mockResolvedValueOnce(mockResponse(200, { storeId: 's-1', userId: 'u-1' }))

    const { registerStore } = await import('./api')

    const result = await registerStore({
      name: 'My Store',
      subdomain: 'mystore',
      address: '1 Main St',
      ownerUsername: 'owner',
      ownerPassword: 'secret',
    })

    expect(result).toEqual({ storeId: 's-1', userId: 'u-1' })
    expect(fetchMock).toHaveBeenCalledWith('/api/stores/register', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        name: 'My Store',
        subdomain: 'mystore',
        address: '1 Main St',
        ownerUsername: 'owner',
        ownerPassword: 'secret',
      }),
    })
    expect(window.location.href).toBe('http://localhost/')
  })

  it('publicApiClient.get does not send auth headers or redirect on 401', async () => {
    fetchMock.mockResolvedValueOnce(mockResponse(401, 'Unauthorized', false))

    const { publicApiClient } = await import('./api')

    await expect(publicApiClient.get('/some-public-endpoint')).rejects.toMatchObject({
      name: 'ApiError',
      status: 401,
      message: 'Unauthorized',
    })

    expect(fetchMock).toHaveBeenCalledWith('/api/some-public-endpoint', {
      method: 'GET',
      headers: {},
    })
    expect(window.location.href).toBe('http://localhost/')
  })
})
