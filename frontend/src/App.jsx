import { useEffect, useState } from 'react'

function App() {
  const [status, setStatus] = useState('Checking...')

  useEffect(() => {
    fetch('/api/health')
      .then((response) => setStatus(response.ok ? 'Connected' : 'Unavailable'))
      .catch(() => setStatus('Unavailable'))
  }, [])

  return (
    <main>
      <h1>Task Manager</h1>
      <p role="status">API: {status}</p>
    </main>
  )
}

export default App
