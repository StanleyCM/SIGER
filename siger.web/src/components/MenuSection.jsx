import ProductCatalog from './ProductCatalog'

export default function MenuSection() {
  return (
    <section id="menu" className="section menu-section" aria-labelledby="menu-title">
      <header className="menu-header">
        <div className="menu-header-text">
          <p className="eyebrow">La carta</p>
          <h2 id="menu-title">Nuestro <em>menú</em></h2>
        </div>
        <p className="menu-header-note">Algo para ti, mucho para compartir. Selecciona una categoría para explorar los platos disponibles.</p>
      </header>
      <ProductCatalog />
    </section>
  )
}
