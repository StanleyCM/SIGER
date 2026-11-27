export default function SiteFooter({ onHome, disabled }) {
  return (
    <footer className="site-footer">
      <div className="site-footer-inner">
        <button type="button" className="wordmark footer-wordmark" disabled={disabled} onClick={onHome} aria-label="Superior Kitchen Essentials, volver al inicio">
          Superior{' '}
          <span>Kitchen Essentials</span>
        </button>
        <div className="site-footer-meta">
          <p className="footer-motto">Buenos encuentros. Buena mesa.</p>
          <div className="footer-links">
            <small>Powered by SIGER</small>
          </div>
        </div>
      </div>
    </footer>
  )
}
