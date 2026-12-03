import { useEffect, useId, useRef, useState } from 'react'
import { getCategories, getProducts } from '../api/catalogApi'
import { formatAmount } from '../utils/format'
import { groupProducts, sortCategories } from '../utils/catalog'
import { MAX_PRODUCT_QUANTITY } from '../config/preorder'
import ProductImage from './ProductImage'

const SKELETON_ITEMS = [0, 1, 2, 3, 4, 5]
const CATEGORY_CACHE_MS = 60_000

export default function ProductCatalog({ onAdd, onDecrease, items = [], disabled = false, compact = false }) {
  const id = useId()
  const [filter, setFilter] = useState({ category: '', page: 1, attempt: 0 })
  const [result, setResult] = useState(null)
  const categoriesCache = useRef(null)
  const key = `${filter.category}:${filter.page}:${filter.attempt}`
  const loading = result?.key !== key
  const sortedCategories = sortCategories(result?.categories || [])

  useEffect(() => {
    const controller = new AbortController()
    const cached = categoriesCache.current
    const categoriesRequest = cached && cached.expiresAt > Date.now()
      ? cached.categories
      : getCategories(controller.signal).then((categories) => {
        if (!controller.signal.aborted) {
          categoriesCache.current = { categories, expiresAt: Date.now() + CATEGORY_CACHE_MS }
        }
        return categories
      })
    Promise.all([categoriesRequest, getProducts(filter.category, filter.page, controller.signal)])
      .then(([categories, products]) => {
        if (!controller.signal.aborted) setResult({ key, categories, products })
      })
      .catch((error) => {
        if (!controller.signal.aborted) setResult({ key, error: error.message })
      })
    return () => controller.abort()
  }, [key, filter.category, filter.page])

  function selectCategory(nextCategory, buttonEl) {
    setFilter((current) => ({ ...current, category: nextCategory, page: 1 }))
    const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
    buttonEl?.scrollIntoView?.({ inline: 'center', block: 'nearest', behavior: reducedMotion ? 'instant' : 'smooth' })
  }

  function renderDishAction(product, quantity) {
    if (!onAdd) return null
    return (
      <div className="dish-action">
        {quantity === 0 ? (
          <button className="button button-outline button-small dish-add" type="button" disabled={disabled}
            aria-label={`Agregar ${product.name}`} onClick={() => onAdd(product)}>Agregar <span aria-hidden="true">+</span></button>
        ) : (
          <div className="quantity-control dish-quantity" role="group" aria-label={`Cantidad en preorden de ${product.name}`}>
            <button type="button" disabled={disabled} aria-label={`Quitar una unidad de ${product.name}`} onClick={() => onDecrease(product.id)}>−</button>
            <output aria-label={`Cantidad de ${product.name} en el catálogo`} aria-live="polite">{quantity}</output>
            <button type="button" disabled={disabled || quantity >= MAX_PRODUCT_QUANTITY} aria-label={`Agregar una unidad de ${product.name}`} onClick={() => onAdd(product)}>+</button>
          </div>
        )}
      </div>
    )
  }

  return (
    <div className={`catalog${compact ? ' catalog-compact' : ''}`} aria-busy={loading}>
      <nav className="category-bar" aria-label="Categorías del menú">
        <div className="category-strip">
          <button type="button" className={`category-tab${filter.category === '' ? ' is-active' : ''}`}
            disabled={disabled || loading} aria-pressed={filter.category === ''}
            onClick={(event) => selectCategory('', event.currentTarget)}>Todas</button>
          {sortedCategories.map((category) => {
            const value = String(category.id)
            const active = filter.category === value
            return (
              <button key={category.id} type="button" className={`category-tab${active ? ' is-active' : ''}`}
                disabled={disabled || loading} aria-pressed={active}
                onClick={(event) => selectCategory(value, event.currentTarget)}>{category.name}</button>
            )
          })}
        </div>
      </nav>

      {loading ? (
        <div className="catalog-skeleton" role="status">
          <span className="sr-only">Cargando el menú…</span>
          <div className="skeleton-grid" aria-hidden="true">
            {SKELETON_ITEMS.map((item) => (
              <div className="skeleton-card" key={item}>
                <div className="skeleton-thumb" />
                <div className="skeleton-lines">
                  <div className="skeleton-line is-title" />
                  <div className="skeleton-line is-desc" />
                  <div className="skeleton-line is-short" />
                </div>
              </div>
            ))}
          </div>
        </div>
      ) : result.error ? (
        <div className="error-message" role="alert">
          <p>{result.error}</p>
          <button className="button button-outline button-small" type="button" disabled={disabled}
            onClick={() => setFilter({ ...filter, attempt: filter.attempt + 1 })}>Volver a intentar</button>
        </div>
      ) : result.products.items.length === 0 ? (
        <p className="empty-state" role="status">{filter.category ? 'No hay productos disponibles en esta categoría.' : 'El menú estará disponible próximamente. Puedes solicitar una reserva sin preorden.'}</p>
      ) : (
        <>
          <div className="catalog-groups">
            {groupProducts(result.categories, result.products.items).map((category) => {
              const withPhoto = category.products.filter((product) => Boolean(product.imageUrl))
              const withoutPhoto = category.products.filter((product) => !product.imageUrl)
              return (
                <section className="catalog-category" key={category.id} aria-labelledby={`${id}-category-${category.id}`}>
                  <div className="category-heading">
                    <h3 className="category-title" id={`${id}-category-${category.id}`}>{category.name}</h3>
                    <span className="category-count" aria-hidden="true">{category.products.length}</span>
                  </div>

                  {withPhoto.length > 0 && (
                    <div className={`dish-photo-grid${withPhoto.length === 1 ? ' is-single' : ''}`}>
                      {withPhoto.map((product) => {
                        const quantity = items.find((item) => item.productId === product.id)?.quantity || 0
                        return (
                          <article className={`dish-card${quantity > 0 ? ' is-selected' : ''}`}
                            key={product.id} aria-labelledby={`${id}-product-${product.id}`}>
                            <ProductImage src={product.imageUrl} name={product.name} />
                            <div className="dish-card-body">
                              <div className="dish-card-head">
                                <h4 id={`${id}-product-${product.id}`}>{product.name}</h4>
                                <span className="price"><span className="sr-only">Precio: </span>{formatAmount(product.price)}</span>
                              </div>
                              {product.description && <p className="dish-description">{product.description}</p>}
                              {renderDishAction(product, quantity)}
                            </div>
                          </article>
                        )
                      })}
                    </div>
                  )}

                  {withoutPhoto.length > 0 && (
                    <div className={`dish-text-list${withoutPhoto.length === 1 ? ' is-single' : ''}`}>
                      {withoutPhoto.map((product) => {
                        const quantity = items.find((item) => item.productId === product.id)?.quantity || 0
                        return (
                          <article className={`dish-entry${quantity > 0 ? ' is-selected' : ''}`}
                            key={product.id} aria-labelledby={`${id}-product-${product.id}`}>
                            <div className="dish-entry-head">
                              <h4 id={`${id}-product-${product.id}`}>{product.name}</h4>
                              <span className="dish-leader" aria-hidden="true" />
                              <span className="price"><span className="sr-only">Precio: </span>{formatAmount(product.price)}</span>
                            </div>
                            {product.description && <p className="dish-description">{product.description}</p>}
                            {renderDishAction(product, quantity)}
                          </article>
                        )
                      })}
                    </div>
                  )}
                </section>
              )
            })}
          </div>
          {result.products.totalPages > 1 && (
            <nav className="pagination" aria-label="Páginas del menú">
              <button className="button button-outline button-small" type="button" disabled={disabled || filter.page === 1}
                onClick={() => setFilter({ ...filter, page: filter.page - 1 })}>Anterior</button>
              <span className="pagination-status">Página {filter.page} de {result.products.totalPages}</span>
              <button className="button button-outline button-small" type="button" disabled={disabled || filter.page >= result.products.totalPages}
                onClick={() => setFilter({ ...filter, page: filter.page + 1 })}>Siguiente</button>
            </nav>
          )}
          <p className="menu-illustrative-note">Fotografías de carácter ilustrativo.</p>
        </>
      )}
    </div>
  )
}
