import { useEffect, useState } from 'react'

function App() {
  const [status, setStatus] = useState('Connecting...')

  useEffect(() => {
    fetch('/api/health')
      .then(response => {
        if (!response.ok) {
          throw new Error('API unavailable')
        }

        return response.text()
      })
      .then(setStatus)
      .catch(() => setStatus('Disconnected'))
  }, [])

  return (
    <main>
      <h1>DocuFlow AI</h1>
      <p>Intelligent Document Processing Platform</p>
      <p>API Status: {status}</p>
    </main>
  )
}

export default App