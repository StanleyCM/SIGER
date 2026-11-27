import { formatAmount } from '../utils/format'

export default function PreOrderConfirmation({ preorder, reservationStatus }) {
  return (
    <div className="preorder-confirmation">
      <div className="preorder-confirmation-head">
        <span className="eyebrow">Preorden vinculada a tu mesa</span>
        <div className="confirmation-title-row">
          {preorder.status !== 'Cancelled' && (
            <span className="confirm-mark is-small" aria-hidden="true">
              <svg viewBox="0 0 24 24" focusable="false"><circle cx="12" cy="12" r="10" /><path d="M8 12.5l2.6 2.6L16.5 9" /></svg>
            </span>
          )}
          <h4>{preorder.status === 'Cancelled' ? 'Preorden cancelada' : 'Preorden registrada'}</h4>
        </div>
      </div>
      <ul className="confirmation-items">
        {preorder.items.map((item) => (
          <li key={item.productId}>
            <div>
              <strong>{item.productName}</strong>
              <span>{item.quantity} × {formatAmount(item.unitPrice)}</span>
              {item.notes && <p>{item.notes}</p>}
            </div>
            {item.subtotal != null && <strong className="confirmation-subtotal">{formatAmount(item.subtotal)}</strong>}
          </li>
        ))}
      </ul>
      <p className="estimated-total">Total de tu preorden <strong>{formatAmount(preorder.total)}</strong></p>
      {reservationStatus === 'Pending' && <p className="field-hint">La reservación permanece pendiente de confirmación.</p>}
    </div>
  )
}
