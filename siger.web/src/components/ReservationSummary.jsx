import { formatVisitDate, formatVisitTime } from '../utils/format'

const statusLabels = { Pending: 'Pendiente', Confirmed: 'Confirmada', Cancelled: 'Cancelada', Completed: 'Completada' }

export default function ReservationSummary({ reservation, compact = false }) {
  const statusClass = reservation.status ? ` status-${reservation.status.toLowerCase()}` : ''
  return (
    <div className={`reservation-pass${compact ? ' is-compact' : ''}`}>
      <div className="pass-header">
        <div>
          <span className="pass-kicker">Superior Kitchen Essentials</span>
          <h4 className="summary-number">Reserva #{reservation.id}</h4>
        </div>
        <span className={`status-badge${statusClass}`}>{statusLabels[reservation.status]}</span>
      </div>

      <div className="pass-details">
        <div className="pass-cell">
          <span className="pass-label">Fecha</span>
          <time className="summary-date" dateTime={reservation.reservationDateTime}>{formatVisitDate(reservation.reservationDateTime)}</time>
        </div>
        <div className="pass-cell">
          <span className="pass-label">Hora · RD</span>
          <span className="summary-time">{formatVisitTime(reservation.reservationDateTime)}</span>
        </div>
        <div className="pass-cell">
          <span className="pass-label">Mesa para</span>
          <span className="summary-people">{reservation.numberOfPeople} {reservation.numberOfPeople === 1 ? 'persona' : 'personas'}</span>
        </div>
      </div>

      {reservation.notes && <p className="summary-notes"><strong>Nota:</strong> {reservation.notes}</p>}
    </div>
  )
}
