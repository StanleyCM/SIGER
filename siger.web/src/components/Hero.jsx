import { restaurantImages } from '../restaurantImages'

export default function Hero() {
  return (
    <section className="hero" aria-labelledby="hero-title">
      <div className="hero-media" aria-hidden="true">
        <picture>
          <source media="(max-width: 767px)" srcSet="/images/shared-table-mobile.webp" />
          <img className="hero-image" src={restaurantImages.hero.src} alt={restaurantImages.hero.alt}
            width="1200" height="1800" fetchPriority="high" draggable={false} />
        </picture>
      </div>

      <header className="hero-masthead" aria-hidden="true">
        <span className="masthead-rule" />
        <span className="masthead-mark">Superior Kitchen Essentials</span>
        <span className="masthead-rule" />
      </header>

      <div className="hero-stage">
        <div className="hero-stage-main">
          <p className="eyebrow hero-eyebrow">El gusto de encontrarnos</p>
          <h1 id="hero-title" className="hero-display">
            <span className="reveal-mask">
              <span className="hero-word-main">Superior</span>
            </span>
            <span className="reveal-mask">
              <span className="hero-word-sub">
                <span className="hero-sub-rule" aria-hidden="true" />
                Kitchen Essentials
              </span>
            </span>
          </h1>
          <p className="hero-tagline">Sabores para compartir.</p>
        </div>

        <div className="hero-seal" aria-hidden="true">
          <svg className="hero-seal-ring" viewBox="0 0 120 120">
            <defs>
              <path id="hero-seal-circle" d="M 60, 60 m -44, 0 a 44,44 0 1,1 88,0 a 44,44 0 1,1 -88,0" />
            </defs>
            <text>
              <textPath href="#hero-seal-circle" startOffset="0%">
                MESA · CARTA · RESERVA · COMPARTIR ·
              </textPath>
            </text>
          </svg>
          <span className="hero-seal-arrow">↓</span>
        </div>
      </div>
    </section>
  )
}
