import { useEffect, useState } from 'react'
import { createReservation, getReservationAvailability } from '../api/reservationsApi'
import { reservationDateRange, reservationDateTime, reservationFormSchedule, reservationSchedule, reservationSlots, validateReservationSchedule } from '../config/reservationSlots'
import { emailError, partySizeLimits, phoneError, sanitizePhone } from '../utils/reservationValidation'
import ReservationDatePicker from './ReservationDatePicker'

function serviceForSlot(slotValue) {
  const match = reservationSlots.find((group) => group.slots.some((item) => item.value === slotValue))
  return match?.label ?? reservationSlots[0].label
}

export default function ReservationForm({ onCreated, initialReservation, availabilityToken, onCancel, onCheckWrite,
  blocked, runWrite = (operation) => operation(), onSubmitReservation = createReservation }) {
  const editing = Boolean(initialReservation)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [uncertainDraft, setUncertainDraft] = useState(null)
  const [checking, setChecking] = useState(false)
  const [date, setDate] = useState(() => reservationFormSchedule(initialReservation?.reservationDateTime).date)
  const [slot, setSlot] = useState(() => reservationFormSchedule(initialReservation?.reservationDateTime).slot)
  const [activeService, setActiveService] = useState(() => serviceForSlot(reservationFormSchedule(initialReservation?.reservationDateTime).slot))
  const [phone, setPhone] = useState(initialReservation?.phone ?? '')
  const [phoneTouched, setPhoneTouched] = useState(false)
  const [email, setEmail] = useState(initialReservation?.email ?? '')
  const [people, setPeople] = useState(initialReservation?.numberOfPeople ?? 2)
  const phoneMessage = editing && phone === initialReservation.phone ? '' : phoneError(phone)
  const emailMessage = emailError(email)
  const [now, setNow] = useState(() => new Date())
  const range = reservationDateRange(now)
  const [availability, setAvailability] = useState(null)
  const [attempt, setAttempt] = useState(0)
  const reservationId = initialReservation?.id
  const original = reservationFormSchedule(initialReservation?.reservationDateTime)
  const originalDate = original.date
  const originalSlot = original.slot
  const originalPeople = initialReservation?.numberOfPeople
  const scheduleChanged = !editing || date !== originalDate || slot !== originalSlot || people !== originalPeople
  const canCheckAvailability = Boolean(date) && date >= range.min && date <= range.max
    && people >= partySizeLimits.min && people <= partySizeLimits.max
  const availabilityKey = `${date}:${people}:${reservationId ?? ''}:${attempt}`
  const loadingAvailability = canCheckAvailability && availability?.key !== availabilityKey
  const availabilityError = availability?.key === availabilityKey ? availability.error : ''
  const isAvailable = (time) => !loadingAvailability && !availabilityError
    && availability?.slots?.some((item) => item.time === time && item.available === true)

  useEffect(() => {
    if (!canCheckAvailability) return
    const controller = new AbortController()
    getReservationAvailability(date, people, { reservationId, token: availabilityToken, signal: controller.signal })
      .then((slots) => {
        if (controller.signal.aborted) return
        if (!Array.isArray(slots) || slots.some((item) => !item || typeof item.time !== 'string' || typeof item.available !== 'boolean')) {
          throw new Error('No pudimos consultar los horarios. Inténtalo de nuevo.')
        }
        setAvailability({ key: availabilityKey, slots })
        const keepOriginal = (current) => date === originalDate && people === originalPeople && current === originalSlot
        setSlot((current) => keepOriginal(current) || slots.some((item) => item.time === current && item.available) ? current : '')
        // If current service has no open future slots for this date, automatically switch to one that does.
        const currentNow = new Date()
        const countOpen = (group) => group.slots.filter((item) =>
          !validateReservationSchedule(date, item.value, currentNow)
          && slots.some((entry) => entry.time === item.value && entry.available === true)).length
        setActiveService((currentService) => {
          const currentGroup = reservationSlots.find((g) => g.label === currentService)
          if (currentGroup && countOpen(currentGroup) > 0) return currentService
          const fallback = reservationSlots.find((g) => countOpen(g) > 0)
          return fallback ? fallback.label : currentService
        })
      })
      .catch((failure) => {
        if (controller.signal.aborted) return
        setAvailability({ key: availabilityKey, error: failure.message })
        setSlot((current) => date === originalDate && people === originalPeople && current === originalSlot ? current : '')
      })
    return () => controller.abort()
  }, [date, people, reservationId, availabilityToken, availabilityKey, canCheckAvailability, originalDate, originalSlot, originalPeople])

  useEffect(() => {
    const timer = setInterval(() => setNow(new Date()), 60_000)
    return () => clearInterval(timer)
  }, [])

  async function submit(event) {
    event.preventDefault()
    if (busy || blocked || uncertainDraft) return
    const fields = new FormData(event.currentTarget)
    const name = fields.get('name').trim()
    if (scheduleChanged) {
      const scheduleError = validateReservationSchedule(date, slot)
      if (scheduleError) { setError(scheduleError); return }
      if (!isAvailable(slot)) { setError('Consulta la disponibilidad y elige un horario disponible.'); return }
      if (!Number.isInteger(people) || people < partySizeLimits.min || people > partySizeLimits.max) {
        setError('Selecciona la cantidad de personas.'); return
      }
    }
    if (!name) { setError('Escribe tu nombre.'); return }
    if (phoneMessage || emailMessage) {
      setPhoneTouched(true)
      setError('')
      event.currentTarget.elements.namedItem(phoneMessage ? 'phone' : 'email').focus()
      return
    }
    const invalid = Array.from(event.currentTarget.elements).find((field) => field.willValidate && !field.validity.valid
      && (scheduleChanged || field.name !== 'time'))
    if (invalid) { setError(`Revisa el campo «${invalid.labels?.[0]?.textContent || invalid.name}».`); invalid.focus(); return }
    const contact = { name, phone, email: email.trim() || null, notes: fields.get('notes').trim() || null }
    const body = editing
      ? Object.fromEntries(Object.entries(contact).filter(([key, value]) => value !== (initialReservation[key] ?? null)))
      : contact
    if (scheduleChanged) {
      body.reservationDateTime = reservationDateTime(date, slot)
      body.numberOfPeople = people
    }
    if (editing && Object.keys(body).length === 0) { setError('No hay cambios que guardar.'); return }
    await runWrite(async () => {
      setBusy(true)
      setError('')
      try { onCreated(await onSubmitReservation(body)) }
      catch (failure) {
        setError(failure.message)
        if (failure.uncertain) setUncertainDraft(body)
        if (failure.status === 409) setAttempt((current) => current + 1)
      } finally { setBusy(false) }
    })
  }

  async function checkWrite() {
    if (checking) return
    setChecking(true)
    try {
      const current = await onCheckWrite()
      const saved = Object.entries(uncertainDraft).every(([key, value]) => key === 'reservationDateTime'
        ? Date.parse(current[key]) === Date.parse(value) : (current[key] ?? null) === value)
      if (saved) onCreated(current)
      else {
        setUncertainDraft(null)
        setError('Los datos del servidor no coinciden con tu borrador. Conservamos lo que escribiste.')
      }
    } catch (failure) { setError(failure.message) }
    finally { setChecking(false) }
  }

  const currentGroup = reservationSlots.find((group) => group.label === activeService) ?? reservationSlots[0]
  const availabilityReady = Boolean(date) && !loadingAvailability && !availabilityError
  const openCountFor = (group) => group.slots.filter((item) => !validateReservationSchedule(date, item.value, now) && isAvailable(item.value)).length

  function selectService(nextLabel) {
    if (nextLabel === activeService) return
    setActiveService(nextLabel)
    if (slot && serviceForSlot(slot) !== nextLabel) {
      setSlot('')
      setError('')
    }
  }

  return (
    <form onSubmit={submit} noValidate className="reservation-form" aria-label={editing ? 'Editar reservación' : 'Solicitar reservación'} aria-busy={busy || checking}>
      <div className="form-header">
        <h3 className="form-title">{editing ? 'Editar tu reserva' : 'Tu próxima visita'}</h3>
        <p className="form-intro">Selecciona cuándo nos visitas y completa tus datos de contacto.</p>
      </div>

      <fieldset className="form-fieldset" disabled={busy || checking || Boolean(uncertainDraft) || blocked}>
        <legend className="sr-only">Datos de tu reserva</legend>

        {/* Block 01 — Date & Party Size */}
        <div className="booking-block">
          <div className="booking-block-head">
            <span className="booking-num">01</span>
            <span>Fecha y comensales</span>
          </div>
          <div className="booking-bar">
            <ReservationDatePicker value={date} min={range.min} max={range.max}
              onChange={(value) => { setDate(value); setSlot(''); setError(''); setNow(new Date()) }} />
            <fieldset className="slot-picker party-field">
              <legend>Cantidad de personas</legend>
              <div className="party-stepper">
                <button type="button" aria-label="Disminuir cantidad de personas" aria-controls="party-count"
                  disabled={people <= partySizeLimits.min}
                  onClick={() => setPeople((current) => Math.max(partySizeLimits.min, current - 1))}>−</button>
                <output id="party-count" aria-live="polite" aria-atomic="true">{people} {people === 1 ? 'persona' : 'personas'}</output>
                <button type="button" aria-label="Aumentar cantidad de personas" aria-controls="party-count"
                  disabled={people >= partySizeLimits.max}
                  onClick={() => setPeople((current) => Math.min(partySizeLimits.max, current + 1))}>+</button>
              </div>
            </fieldset>
          </div>
          <p className="field-hint" id="time-hint">Hora de República Dominicana (UTC−04:00) · Hasta {reservationSchedule.maxAdvanceDays} días de anticipación.</p>
        </div>

        {/* Block 02 — Segmented Almuerzo | Cena Real-time Availability */}
        <div className="booking-block">
          <div className="booking-block-head">
            <span className="booking-num">02</span>
            <span>Horario disponible</span>
          </div>

          <div className={`service-segment${currentGroup.label === reservationSlots[1]?.label ? ' is-second' : ''}`} role="group" aria-label="Franja horaria">
            <span className="service-segment-indicator" aria-hidden="true" />
            {reservationSlots.map((group) => {
              const active = group.label === currentGroup.label
              const openCount = availabilityReady ? openCountFor(group) : null
              return (
                <button key={group.label} type="button"
                  className={`service-tab${active ? ' is-active' : ''}`}
                  aria-pressed={active}
                  onClick={() => selectService(group.label)}>
                  <span>{group.label}</span>
                  {openCount !== null && (
                    <span className={`service-badge${openCount === 0 ? ' is-empty' : ''}`}>
                      {openCount === 0 ? 'Sin cupo' : openCount}
                    </span>
                  )}
                </button>
              )
            })}
          </div>

          <fieldset className="slot-picker" aria-describedby="slot-hint" aria-busy={loadingAvailability}>
            <legend className="sr-only">Horario</legend>
            <p className="field-hint slot-status" id="slot-hint" role="status">{!date ? 'Selecciona una fecha para ver los horarios disponibles.'
              : loadingAvailability ? 'Consultando disponibilidad…'
                : availabilityError ? availabilityError : 'Elige un horario. Gris = no disponible o pasado.'}</p>
            {availabilityError && <button className="text-button availability-retry" type="button"
              onClick={() => setAttempt((current) => current + 1)}>Reintentar disponibilidad</button>}

            <div className="slot-group">
              <div className={`slot-options${loadingAvailability ? ' is-loading-slots' : ''}`}>
                {currentGroup.slots.map((item) => (
                  <label className="slot-choice" key={item.value}>
                    <input type="radio" name="time" value={item.value} checked={slot === item.value} required
                      disabled={Boolean(validateReservationSchedule(date, item.value, now)) || !isAvailable(item.value)}
                      onChange={() => { setSlot(item.value); setError('') }} />
                    <span>{item.label}</span>
                  </label>
                ))}
              </div>
              {availabilityReady && openCountFor(currentGroup) === 0 && (
                <p className="field-hint slot-empty-note">No hay horarios disponibles en {currentGroup.label.toLowerCase()}. Prueba con otra franja o fecha.</p>
              )}
            </div>
          </fieldset>
        </div>

        {/* Block 03 — Guest Contact Details */}
        <div className="booking-block">
          <div className="booking-block-head">
            <span className="booking-num">03</span>
            <span>Datos de contacto</span>
          </div>
          <div className="form-grid">
            <label>Nombre<input name="name" defaultValue={initialReservation?.name ?? ''} autoComplete="name" required maxLength={150} placeholder="Tu nombre y apellido" /></label>
            <div>
              <label>Teléfono<input name="phone" type="tel" inputMode="numeric" autoComplete="tel" required
                value={phone} onChange={(event) => { setPhone(sanitizePhone(event.target.value)); setPhoneTouched(true) }}
                onBlur={() => setPhoneTouched(true)} aria-invalid={phoneTouched && Boolean(phoneMessage)}
                aria-describedby={phoneTouched && phoneMessage ? 'phone-error' : undefined} placeholder="Tu número de contacto" /></label>
              {phoneTouched && phoneMessage && <p className="field-error" id="phone-error" aria-live="polite">{phoneMessage}</p>}
            </div>
            <div className="full-width">
              <label>Correo (opcional)<input name="email" type="email" autoComplete="email" maxLength={150}
                value={email} onChange={(event) => setEmail(event.target.value)} aria-invalid={Boolean(emailMessage)}
                aria-describedby={emailMessage ? 'email-error' : undefined} placeholder="nombre@correo.com" /></label>
              {emailMessage && <p className="field-error" id="email-error" aria-live="polite">{emailMessage}</p>}
            </div>
            <label className="full-width">Observaciones (opcional)<textarea name="notes" defaultValue={initialReservation?.notes ?? ''} rows="2" maxLength={500} placeholder="Alergias, ocasión especial o preferencias (máximo 500 caracteres)" /></label>
          </div>
        </div>
      </fieldset>

      {error && <p className="error-message" role="alert">{error}</p>}

      <div className="form-submit">
        <button className="button button-primary" type="submit" disabled={busy || blocked || Boolean(uncertainDraft) || (scheduleChanged && (loadingAvailability || Boolean(availabilityError)))}>
          {busy ? 'Guardando reserva…' : editing ? 'Guardar cambios' : 'Solicitar reserva'}
        </button>
        {uncertainDraft && onCheckWrite && <button className="text-button" type="button" disabled={checking} onClick={checkWrite}>
          {checking ? 'Consultando…' : 'Consultar cambios guardados'}</button>}
        {editing && <button className="text-button" type="button" disabled={busy || checking || Boolean(uncertainDraft)}
          onClick={onCancel}>Cancelar edición</button>}
        <span className="field-hint">Sujeta a disponibilidad y confirmación.</span>
      </div>
    </form>
  )
}
