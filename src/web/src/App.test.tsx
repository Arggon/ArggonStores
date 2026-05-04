import { render } from '@testing-library/react'

import App from './App'

test('App mounts', () => {
  render(<App />)
  expect(document.body).toBeTruthy()
})
