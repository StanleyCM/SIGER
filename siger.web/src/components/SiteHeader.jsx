import { useLayoutEffect, useRef, useState } from 'react'

export default function SiteHeader({ view, onNavigate, onResume, disabled }) {
  const navRef = useRef(null)
  const menuRef = useRef(null)
  const reservationRef = useRef(null)
  const [indicator, setIndicator] = useState({ x: 0, width: 0, visible: false })
  const hasResume = Boolean(onResume)

  useLayoutEffect(() => {
    function measure() {
      const target = view === 'menu' ? menuRef.current : view === 'reservation' ? reservationRef.current : null
      if (!target || !navRef.current) {
        setIndicator((prev) => (prev.visible ? { ...prev, visible: false } : prev))
        return
      }
      setIndicator({ x: target.offsetLeft, width: target.offsetWidth, visible: true })
    }

    measure()
    if (typeof ResizeObserver === 'function' && navRef.current) {
      const observer = new ResizeObserver(measure)
      observer.observe(navRef.current)
      return () => observer.disconnect()
    }
    window.addEventListener('resize', measure)
    return () => window.removeEventListener('resize', measure)
  }, [view, hasResume])

  return (
    <nav ref={navRef} className="floating-nav" aria-label="Navegación principal"
      style={{
        '--ind-x': `${indicator.x}px`,
        '--ind-w': `${indicator.width}px`,
        '--ind-o': indicator.visible ? 1 : 0,
      }}>
      <span className="floating-nav-indicator" aria-hidden="true" />
      <button ref={menuRef} type="button" className="floating-nav-item" disabled={disabled}
        aria-pressed={view === 'menu'} aria-controls="menu-view" onClick={() => onNavigate('menu')}>
        <svg className="nav-icon" viewBox="0 0 20 20" aria-hidden="true">
          <path d="M4 5.5h12M4 10h12M4 14.5h8" />
        </svg>
        <span>MENU</span>
      </button>
      <button ref={reservationRef} type="button" className="floating-nav-item floating-nav-accent" disabled={disabled}
        aria-pressed={view === 'reservation'} aria-controls="reservation-view" onClick={() => onNavigate('reservation')}>
        <svg className="nav-icon" viewBox="0 0 20 20" aria-hidden="true">
          <rect x="3" y="4.5" width="14" height="12.5" rx="2" />
          <path d="M6.5 2.5v3.5M13.5 2.5v3.5M3 8.5h14" />
        </svg>
        <span>RESERVA</span>
      </button>
      {onResume && view !== 'reservation' && (
        <button type="button" className="floating-nav-item floating-nav-resume" disabled={disabled}
          aria-label="Volver a mi reserva" aria-controls="reservation-view" onClick={onResume}>
          <span className="nav-live-dot" aria-hidden="true" />
          <span>MI RESERVA</span>
        </button>
      )}
    </nav>
  )
}
