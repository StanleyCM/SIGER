export default function SiteHeader({ view, onNavigate, onResume, disabled }) {
  return (
    <nav className="floating-nav" aria-label="Navegación principal">
      <button type="button" className="floating-nav-item" disabled={disabled}
        aria-pressed={view === 'menu'} aria-controls="menu-view" onClick={() => onNavigate('menu')}>
        <svg className="nav-icon" viewBox="0 0 20 20" aria-hidden="true">
          <path d="M4 5.5h12M4 10h12M4 14.5h8" />
        </svg>
        <span>MENU</span>
      </button>
      <button type="button" className="floating-nav-item floating-nav-accent" disabled={disabled}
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
