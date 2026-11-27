import { useEffect, useRef, useState } from 'react'
import { flushSync } from 'react-dom'
import SiteHeader from './components/SiteHeader'
import Hero from './components/Hero'
import HomeGallery from './components/HomeGallery'
import MenuSection from './components/MenuSection'
import ReservationFlow from './components/ReservationFlow'
import SiteFooter from './components/SiteFooter'
import './App.css'

const VIEW_TITLES = {
  home: 'Superior Kitchen Essentials · Menú y reservaciones',
  menu: 'La Carta · Superior Kitchen Essentials',
  reservation: 'Reservar mesa · Superior Kitchen Essentials',
}

function BackHomeButton({ onClick, disabled }) {
  return (
    <button className="back-home" type="button" disabled={disabled} onClick={onClick} aria-label="← Volver al inicio">
      <span className="back-home-circle" aria-hidden="true">
        <svg viewBox="0 0 16 16" focusable="false">
          <path d="M10.5 3.5 6 8l4.5 4.5" />
        </svg>
      </span>
      <span className="back-home-label">Volver al inicio</span>
    </button>
  )
}

export default function App() {
  const [view, setView] = useState('home')
  const [reservationSession, setReservationSession] = useState(0)
  const [visited, setVisited] = useState({ menu: false, reservation: false })
  const [hasReservation, setHasReservation] = useState(false)
  const [writing, setWriting] = useState(false)
  const writeLock = useRef(false)
  const main = useRef(null)
  const scrollMemory = useRef({ home: 0, menu: 0 })
  const activeTransition = useRef(null)

  async function runWrite(operation) {
    if (writeLock.current) return
    writeLock.current = true
    setWriting(true)
    try { await operation() }
    finally {
      writeLock.current = false
      setWriting(false)
    }
  }

  function transitionTo(updateState) {
    if (typeof window !== 'undefined' && (view === 'home' || view === 'menu')) {
      scrollMemory.current[view] = window.scrollY
    }
    const reduced = typeof window !== 'undefined'
      && window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
    const canViewTransition = typeof document !== 'undefined'
      && typeof document.startViewTransition === 'function'
      && !reduced

    if (canViewTransition) {
      activeTransition.current?.skipTransition?.()
      const transition = document.startViewTransition(() => {
        flushSync(updateState)
      })
      activeTransition.current = transition
      // Canceling a superseded transition rejects ready, even though its update still runs.
      transition.ready.catch((error) => {
        if (error.name !== 'AbortError') console.error(error)
      })
      transition.finished.finally(() => {
        if (activeTransition.current === transition) activeTransition.current = null
      })
    } else {
      updateState()
    }
  }

  function navigate(next) {
    if (writeLock.current) return
    transitionTo(() => {
      if (next === 'reservation') {
        setHasReservation(false)
        setReservationSession((session) => session + 1)
      }
      setVisited((previous) => ({ ...previous, [next]: true }))
      setView(next)
    })
  }

  function resumeReservation() {
    if (writeLock.current) return
    transitionTo(() => setView('reservation'))
  }

  useEffect(() => {
    document.title = VIEW_TITLES[view] ?? VIEW_TITLES.home
  }, [view])

  useEffect(() => {
    main.current?.focus({ preventScroll: true })
    if (typeof window === 'undefined') return
    if (view === 'home' || view === 'menu') {
      const savedY = scrollMemory.current[view] || 0
      window.scrollTo({ top: savedY, behavior: 'instant' })
    } else {
      window.scrollTo({ top: 0, behavior: 'instant' })
    }
  }, [view, reservationSession])

  return (
    <>
      <a className="skip-link" href="#contenido">Saltar al contenido</a>
      <div id="inicio" className="app-frame">
        <main id="contenido" ref={main} tabIndex={-1}>
          <div hidden={view !== 'home'} className="home-view">
            <Hero />
            <HomeGallery onNavigate={navigate} disabled={writing} />
          </div>
          <div id="menu-view" className="page-shell internal-view" hidden={view !== 'menu'}>
            {visited.menu && (
              <>
                <div className="internal-topbar">
                  <BackHomeButton onClick={() => navigate('home')} />
                  <span className="internal-brand" aria-hidden="true">Superior · Kitchen Essentials</span>
                </div>
                <MenuSection />
              </>
            )}
          </div>
          <div id="reservation-view" className="page-shell internal-view" hidden={view !== 'reservation'}>
            {visited.reservation && (
              <>
                <div className="internal-topbar">
                  <BackHomeButton disabled={writing} onClick={() => navigate('home')} />
                  <button className="topbar-menu-link" type="button" disabled={writing} onClick={() => navigate('menu')}>Ver menú</button>
                  <span className="internal-brand" aria-hidden="true">Superior · Kitchen Essentials</span>
                </div>
                <ReservationFlow key={reservationSession} runWrite={runWrite} writing={writing}
                  onActiveChange={setHasReservation} />
              </>
            )}
          </div>
        </main>
        <SiteFooter disabled={writing} onHome={() => navigate('home')} />
        <SiteHeader view={view} onNavigate={navigate} disabled={writing}
          onResume={hasReservation ? resumeReservation : undefined} />
      </div>
    </>
  )
}
