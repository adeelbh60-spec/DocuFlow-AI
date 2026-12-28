import '@testing-library/jest-dom/vitest'

// Polyfill ResizeObserver for Recharts responsive containers in jsdom
class ResizeObserverStub {
  observe() {}
  unobserve() {}
  disconnect() {}
}

globalThis.ResizeObserver = ResizeObserverStub as unknown as typeof ResizeObserver

// Stub URL.createObjectURL / revokeObjectURL for jsdom Blob instances in Vitest
URL.createObjectURL = () => 'blob:http://localhost/mock-preview'
URL.revokeObjectURL = () => {}
