import { useEffect, useRef, useState } from 'react'
import ReservationForm from './ReservationForm'
import ReservationSummary from './ReservationSummary'
import PreOrderBuilder from './PreOrderBuilder'
import PreOrderConfirmation from './PreOrderConfirmation'
import { restaurantImages } from '../restaurantImages'
import { getPreOrder, getReservation, updateReservation } from '../api/reservationsApi'

export default function ReservationFlow({ runWrite, writing, onActiveChange }) {
  const [step, setStep] = useState('reservation')
  const [reservation, setReservation] = useState(null)
  const [credential, setCredential] = useState(null)
  const [preorder, setPreorder] = useState(null)
  const [preorderBusy, setPreorderBusy] = useState(false)
  const [editing, setEditing] = useState(null)
  const [updated, setUpdated] = useState(false)
  const [checking, setChecking] = useState(false)
  const [refreshMessage, setRefreshMessage] = useState('')
  const [refreshError, setRefreshError] = useState('')
  const [preorderUncertain, setPreorderUncertain] = useState(false)
  const [now, setNow] = useState(() => Date.now())
  const refreshRequest = useRef(null)
  const preorderSummary = useRef(null)
  const panel = useRef(null)
  const resetFocus = useRef(false)
  const heading = useRef(null)
  const reservationId = reservation?.id
  const isFuture = reservation && Date.parse(reservation.reservationDateTime) > now
  const canEdit = isFuture && reservation.status === 'Pending'
  const canPreOrder = isFuture && ['Pending', 'Confirmed'].includes(reservation.status)
  const isFormView = step === 'reservation' || Boolean(editing)
  const isPreOrderView = !editing && step === 'preorder'

  useEffect(() => () => refreshRequest.current?.abort(), [])
  useEffect(() => {
    if (!reservationId) return
    const timer = setInterval(() => setNow(Date.now()), 60_000)
    return () => clearInterval(timer)
  }, [reservationId])
  useEffect(() => {
    if (editing) panel.current?.querySelector('input[name="name"]')?.focus()
    else if (step !== 'reservation') heading.current?.focus()
    else if (resetFocus.current) {
      panel.current?.querySelector('input[name="name"]')?.focus()
      resetFocus.current = false
    }
  }, [step, editing])

  function created(result) {
    setNow(Date.now())
    setReservation(result.reservation)
    setCredential({ token: result.accessToken, expiresAt: result.accessTokenExpiresAt })
    onActiveChange(true)
    setStep('choice')
  }
  function finish() { setStep('done') }
  function newReservation() {
    if (preorderBusy) return
    setCredential(null)
    setReservation(null)
    setPreorder(null)
    setPreorderBusy(false)
    setEditing(null)
    setUpdated(false)
    setPreorderUncertain(false)
    setRefreshError('')
    setRefreshMessage('')
    onActiveChange(false)
    resetFocus.current = true
    setStep('reservation')
  }

  function applyReservation(current) {
    setNow(Date.now())
    setReservation(current)
    setCredential((previous) => ({ ...previous, expiresAt: current.accessExpiresAt ?? previous.expiresAt }))
  }

  async function checkEdit() {
    const current = await getReservation(reservation.id, credential.token)
    applyReservation(current)
    return current
  }

  async function refresh() {
    if (refreshRequest.current || writing) return
    const controller = new AbortController()
    refreshRequest.current = controller
    setChecking(true)
    setRefreshMessage('')
    setRefreshError('')
    const [current, order] = await Promise.allSettled([
      getReservation(reservation.id, credential.token, controller.signal),
      getPreOrder(reservation.id, credential.token, controller.signal),
    ])
    refreshRequest.current = null
    if (controller.signal.aborted) return
    const errors = new Set()
    if (current.status === 'fulfilled') applyReservation(current.value)
    else errors.add(current.reason.message)
    if (order.status === 'fulfilled') {
      setPreorder(order.value)
      setPreorderUncertain(false)
      setStep('done')
    } else if (order.reason.status === 404 && !preorder && current.status === 'fulfilled') {
      if (preorderUncertain) setRefreshMessage('No hay una preorden registrada en este momento. Conservamos tu selección.')
      setPreorderUncertain(false)
    } else errors.add(order.reason.message)
    if (errors.size) setRefreshError([...errors].join(' '))
    else if (!preorderUncertain || order.status === 'fulfilled') setRefreshMessage('Estado consultado.')
    setChecking(false)
  }

  return (
    <section id="reservacion"
      className={`section reservation-section${isFormView ? ' mode-form' : isPreOrderView ? ' mode-preorder' : ' mode-summary'}`}
      aria-labelledby="reservation-title">

      {isFormView && (
        <aside className="reservation-aside">
          <p className="eyebrow">Reservaciones</p>
          <h2 id="reservation-title">Un momento <span className="title-line">para <em>disfrutar.</em></span></h2>
          <p className="reservation-aside-copy">Sin cuenta ni pago anticipado. Después de confirmar podrás añadir una preorden opcional.</p>
          <figure className="reservation-photo">
            <img src={restaurantImages.atmosphere.src} alt={restaurantImages.atmosphere.alt} width="1400" height="1000" loading="lazy" draggable={false} />
          </figure>
        </aside>
      )}

      <div className="reservation-content" ref={panel}>
        {!isFormView && <h2 id="reservation-title" className="sr-only">Tu reservación</h2>}

        <ol className="steps" aria-label="Pasos de tu visita">
          <li className={step === 'reservation' ? 'current' : 'done'}>01 · Reservación</li>
          <li className={step === 'preorder' ? 'current' : preorder ? 'done' : ''}>02 · Preorden opcional</li>
        </ol>

        {editing && (
          <ReservationForm initialReservation={editing} availabilityToken={credential.token} onCancel={() => setEditing(null)}
            runWrite={runWrite} blocked={!canEdit} onCheckWrite={checkEdit}
            onSubmitReservation={(body) => updateReservation(reservation.id, credential.token, body)}
            onCreated={(result) => {
              applyReservation(result)
              setUpdated(true)
              setEditing(null)
            }} />
        )}

        <div hidden={Boolean(editing)}>
          {step === 'reservation' ? (
            <ReservationForm onCreated={created} runWrite={runWrite} />
          ) : (
            <div className="reservation-confirmation">
              <header className="confirmation-header">
                <p className="eyebrow">{isPreOrderView ? 'Paso 02 · Selección anticipada' : 'Confirmación de solicitud'}</p>
                <div className="confirmation-title-row">
                  {!isPreOrderView && (
                    <span className="confirm-mark" aria-hidden="true">
                      <svg viewBox="0 0 24 24" focusable="false"><circle cx="12" cy="12" r="10" /><path d="M8 12.5l2.6 2.6L16.5 9" /></svg>
                    </span>
                  )}
                  <h3 className="confirmation-title" tabIndex="-1" ref={heading}>
                    {isPreOrderView ? 'Elige tu preorden' : updated ? 'Reserva actualizada' : 'Reserva recibida'}
                  </h3>
                </div>
              </header>

              <ReservationSummary reservation={reservation} compact={isPreOrderView} />

              <div className="confirmation-toolbar" role="group" aria-label="Gestionar esta reserva">
                {credential && (
                  <button className="button button-small button-outline" type="button" disabled={writing || checking} onClick={refresh}>
                    {checking ? 'Consultando estado…' : 'Consultar estado'}
                  </button>
                )}
                {canEdit && credential && (
                  <button className="button button-small button-outline" type="button" disabled={writing || checking}
                    onClick={() => setEditing(reservation)}>Editar reserva</button>
                )}
                {preorder && (
                  <button className="text-button" type="button" onClick={() => preorderSummary.current?.focus()}>Ver preorden</button>
                )}
              </div>

              {refreshError && <p className="error-message" role="alert">{refreshError}</p>}
              {refreshMessage && <p className="field-hint status-feedback" role="status">{refreshMessage}</p>}

              {!preorder && step !== 'preorder' && credential && canPreOrder && (
                <div className="preorder-invite">
                  <div className="preorder-invite-text">
                    <p className="eyebrow">Opcional · Sin pago en línea</p>
                    <h4>¿Deseas adelantar tus platos?</h4>
                    <p>Selecciona tu preorden ahora; solo se activa en cocina cuando llegues al restaurante.</p>
                  </div>
                  <button className="button button-primary" type="button" disabled={checking} onClick={() => setStep('preorder')}>
                    Hacer preorden
                  </button>
                </div>
              )}

              {step === 'preorder' && (
                <PreOrderBuilder reservationId={reservation.id} token={credential.token} expiresAt={credential.expiresAt}
                  busy={preorderBusy} setBusy={setPreorderBusy}
                  runWrite={runWrite} blocked={checking || preorderUncertain || !canPreOrder}
                  onUncertain={(message) => { setPreorderUncertain(true); setRefreshMessage(''); setRefreshError(message) }}
                  onCreated={(result) => { setPreorder(result); setRefreshMessage(''); setRefreshError(''); setStep('done') }} onFinish={finish} />
              )}

              {step === 'done' && preorder && (
                <div className="completion" role="status" tabIndex="-1" ref={preorderSummary}>
                  <PreOrderConfirmation preorder={preorder} reservationStatus={reservation.status} />
                </div>
              )}

              <div className="session-note">
                <p className="field-hint">Si recargas o cierras la página perderás el acceso desde esta sesión. Conserva el número #{reservation.id} para identificar tu solicitud.</p>
                <button className="text-button session-reset" type="button" disabled={writing || checking} onClick={newReservation}>Nueva reserva</button>
              </div>
            </div>
          )}
        </div>
      </div>
    </section>
  )
}
