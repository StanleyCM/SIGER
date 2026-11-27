import { useEffect, useId, useRef, useState } from 'react'
import { createPreOrder } from '../api/reservationsApi'
import { formatAmount } from '../utils/format'
import ProductCatalog from './ProductCatalog'
import { MAX_PREORDER_PRODUCTS, MAX_PRODUCT_QUANTITY } from '../config/preorder'

const FOCUSABLE_SELECTOR = 'button:not(:disabled), [href], input:not(:disabled), select:not(:disabled), textarea:not(:disabled), [tabindex]:not([tabindex="-1"])'

export default function PreOrderBuilder({ reservationId, token, expiresAt, onCreated, onFinish, busy, setBusy,
  blocked, onUncertain, runWrite = (operation) => operation() }) {
  const titleId = useId()
  const [items, setItems] = useState([])
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')
  const [drawerOpen, setDrawerOpen] = useState(false)
  const triggerRef = useRef(null)
  const closeRef = useRef(null)
  const sheetRef = useRef(null)
  const totalUnits = items.reduce((sum, item) => sum + item.quantity, 0)
  const estimatedTotal = items.reduce((sum, item) => sum + item.price * item.quantity, 0)

  useEffect(() => {
    if (!drawerOpen || typeof window.matchMedia !== 'function') return
    const media = window.matchMedia('(max-width: 1023px)')
    const onMediaChange = (event) => {
      if (!event.matches) setDrawerOpen(false)
    }
    media.addEventListener('change', onMediaChange)
    return () => media.removeEventListener('change', onMediaChange)
  }, [drawerOpen])

  useEffect(() => {
    if (!drawerOpen) return
    closeRef.current?.focus()
    function handleKeyDown(event) {
      if (event.key === 'Escape') {
        event.preventDefault()
        setDrawerOpen(false)
        triggerRef.current?.focus()
        return
      }
      if (event.key === 'Tab' && sheetRef.current) {
        const focusables = Array.from(sheetRef.current.querySelectorAll(FOCUSABLE_SELECTOR))
          .filter((el) => el.offsetParent !== null || el === document.activeElement)
        if (focusables.length === 0) return
        const first = focusables[0]
        const last = focusables[focusables.length - 1]
        if (event.shiftKey && (document.activeElement === first || !sheetRef.current.contains(document.activeElement))) {
          event.preventDefault()
          last.focus()
        } else if (!event.shiftKey && (document.activeElement === last || !sheetRef.current.contains(document.activeElement))) {
          event.preventDefault()
          first.focus()
        }
      }
    }
    window.addEventListener('keydown', handleKeyDown)
    return () => window.removeEventListener('keydown', handleKeyDown)
  }, [drawerOpen])

  function closeDrawer() {
    setDrawerOpen(false)
    triggerRef.current?.focus()
  }

  function add(product) {
    const existing = items.find((item) => item.productId === product.id)
    if ((!existing && items.length >= MAX_PREORDER_PRODUCTS) || existing?.quantity >= MAX_PRODUCT_QUANTITY) {
      setError('Puedes elegir hasta 50 productos distintos y 100 unidades de cada uno.'); return
    }
    setItems(existing ? items.map((item) => item.productId === product.id ? { ...item, quantity: item.quantity + 1 } : item)
      : [...items, { productId: product.id, name: product.name, price: product.price, quantity: 1, notes: '' }])
    setError('')
    setNotice(`${product.name} agregado a tu selección.`)
  }

  function change(id, patch) { setItems(items.map((item) => item.productId === id ? { ...item, ...patch } : item)) }

  function changeQuantity(id, delta) {
    setItems((current) => current.map((item) => item.productId === id
      ? { ...item, quantity: Math.max(0, Math.min(MAX_PRODUCT_QUANTITY, item.quantity + delta)) }
      : item).filter((item) => item.quantity > 0))
  }

  async function submit(event) {
    event.preventDefault()
    if (busy || blocked || items.length === 0) return
    if (new Date(expiresAt) <= new Date()) { setError('El acceso a esta reserva venció. Contacta al restaurante para continuar.'); return }
    await runWrite(async () => {
      setBusy(true)
      setError('')
      try {
        const result = await createPreOrder(reservationId, token, items)
        setDrawerOpen(false)
        onCreated(result)
      } catch (failure) {
        if (onUncertain && (failure.uncertain || failure.status === 409)) onUncertain(failure.message)
        else setError(failure.message)
      } finally { setBusy(false) }
    })
  }

  return (
    <div className="preorder-builder">
      <div className="preorder-workspace">
        <div className="preorder-catalog-col">
          <div className="preorder-info-strip">
            <p>Preorden opcional · Sin cobro en línea · Se activa en cocina al llegar al restaurante.</p>
          </div>
          <ProductCatalog compact onAdd={add} onDecrease={(id) => changeQuantity(id, -1)} items={items} disabled={busy} />
          <p className="field-hint preorder-notice" role="status">{notice}</p>
        </div>

        <aside className={`cart-column${drawerOpen ? ' is-drawer-open' : ''}`}>
          {/* Mobile bottom bar trigger (replaces dock cleanly in <=1023px) */}
          <button ref={triggerRef} type="button" className="cart-mobile-bar"
            aria-haspopup="dialog" aria-expanded={drawerOpen} aria-controls="preorder-cart-sheet"
            onClick={() => setDrawerOpen(true)}>
            <span className="cart-mobile-left">
              <strong>Tu selección</strong>
              <span key={totalUnits} className="cart-mobile-count count-pop">{totalUnits} {totalUnits === 1 ? 'unidad' : 'unidades'}</span>
            </span>
            <span className="cart-mobile-right">
              {totalUnits > 0 && <strong className="cart-mobile-total">{formatAmount(estimatedTotal)}</strong>}
              <span className="cart-mobile-toggle">Ver</span>
            </span>
          </button>

          {drawerOpen && <div className="cart-backdrop" aria-hidden="true" onClick={closeDrawer} />}

          <div ref={sheetRef} id="preorder-cart-sheet" className="cart-sheet-shell"
            role={drawerOpen ? 'dialog' : undefined}
            aria-modal={drawerOpen ? 'true' : undefined}
            aria-labelledby={drawerOpen ? titleId : undefined}>
            <form onSubmit={submit} className="selection cart-panel" aria-label="Tu preorden" aria-busy={busy}>
              <div className="selection-header">
                <div className="selection-title-group">
                  <h4 id={titleId}>Tu selección</h4>
                  <span key={totalUnits} className="selection-count count-pop" aria-live="polite">
                    {totalUnits} {totalUnits === 1 ? 'unidad' : 'unidades'}
                  </span>
                </div>
                <button ref={closeRef} type="button" className="cart-sheet-close" aria-label="Cerrar selección" onClick={closeDrawer}>×</button>
              </div>

              <div className="cart-body">
                {items.length === 0 ? (
                  <p className="field-hint selection-empty">Aún no has agregado productos.</p>
                ) : (
                  <ul className="selected-items">
                    {items.map((item) => (
                      <li key={item.productId} className="cart-item">
                        <div className="selected-top">
                          <strong>{item.name}</strong>
                          <span className="selected-subtotal">{formatAmount(item.price * item.quantity)}</span>
                        </div>
                        <div className="quantity-row">
                          <div className="quantity-control">
                            <button type="button" disabled={busy} aria-label={`Disminuir ${item.name}`} onClick={() => changeQuantity(item.productId, -1)}>−</button>
                            <output aria-label={`Cantidad de ${item.name}`}>{item.quantity}</output>
                            <button type="button" disabled={busy || item.quantity >= MAX_PRODUCT_QUANTITY} aria-label={`Aumentar ${item.name}`} onClick={() => changeQuantity(item.productId, 1)}>+</button>
                          </div>
                          <span className="unit-price">{formatAmount(item.price)} c/u</span>
                          <button className="text-button remove-item" type="button" disabled={busy} aria-label={`Eliminar ${item.name}`} onClick={() => setItems(items.filter((i) => i.productId !== item.productId))}>Eliminar</button>
                        </div>
                        <label className="cart-note-field">
                          Nota para {item.name} (opcional)
                          <textarea value={item.notes} disabled={busy} rows="2" maxLength={300} placeholder="Sin cebolla, término medio…" onChange={(e) => change(item.productId, { notes: e.target.value })} />
                        </label>
                      </li>
                    ))}
                  </ul>
                )}
              </div>

              <div className="cart-footer">
                {items.length > 0 && (
                  <p className="estimated-total">Total estimado <strong>{formatAmount(estimatedTotal)}</strong></p>
                )}
                <p className="field-hint">No se realiza ningún pago en línea. El total definitivo se calcula al guardar.</p>
                {error && <p className="error-message" role="alert">{error}</p>}
                <div className="cart-actions">
                  <button className="button button-primary" type="submit" disabled={busy || blocked || items.length === 0}>
                    {busy ? 'Guardando preorden…' : 'Guardar preorden'}
                  </button>
                  <button className="text-button" type="button" disabled={busy} onClick={onFinish}>Finalizar sin preorden</button>
                </div>
              </div>
            </form>
          </div>
        </aside>
      </div>
    </div>
  )
}
