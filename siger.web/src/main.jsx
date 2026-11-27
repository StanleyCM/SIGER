import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import App from './App.jsx'

const fontStylesheet = document.getElementById('web-fonts')
if (fontStylesheet?.sheet) {
  fontStylesheet.media = 'all'
} else {
  fontStylesheet?.addEventListener('load', () => { fontStylesheet.media = 'all' }, { once: true })
}

createRoot(document.getElementById('root')).render(
  <StrictMode>
    <App />
  </StrictMode>,
)
