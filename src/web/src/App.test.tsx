import { render } from '@testing-library/react'
import { vi } from 'vitest'

vi.mock('./hooks/useSyncQueue', () => ({
  useSyncQueue: () => ({
    pendingCount: 0,
    enqueueAndTrySync: vi.fn(),
    lastSyncError: null,
  }),
}))

import App from './App'

test('App mounts', () => {
  render(<App />)
  expect(document.body).toBeTruthy()
})
