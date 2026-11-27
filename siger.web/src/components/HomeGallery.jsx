import { restaurantImages } from '../restaurantImages'
import { useScrollReveal } from '../hooks/useScrollReveal'

export default function HomeGallery({ onNavigate, disabled }) {
  const [chapterOneRef, chapterOneVisible] = useScrollReveal()
  const [chapterTwoRef, chapterTwoVisible] = useScrollReveal()
  const [chapterThreeRef, chapterThreeVisible] = useScrollReveal()

  return (
    <>
      {/* Chapter 01 — Editorial story with masked photograph reveal */}
      <section ref={chapterOneRef} className={`story-gallery reveal${chapterOneVisible ? ' is-visible' : ''}`} aria-labelledby="share-title">
        <span className="story-monogram" aria-hidden="true">S</span>
        <div className="story-grid">
          <div className="story-lead-col">
            <p className="eyebrow">01 / A la mesa</p>
            <h2 id="share-title">El placer<br />de <em>compartir.</em></h2>
            <p className="story-copy">Cada plato nace para disfrutarse sin prisa, alrededor de la mesa y en buena compañía.</p>
            <dl className="story-pillars">
              <div>
                <dt>Carta viva</dt>
                <dd>Explora los platos disponibles por categoría.</dd>
              </div>
              <div>
                <dt>Reserva directa</dt>
                <dd>Sin cuenta ni pago anticipado.</dd>
              </div>
            </dl>
          </div>
          <figure className="story-feature">
            <div className="story-feature-frame photo-reveal-mask">
              <img src={restaurantImages.menu.src} alt={restaurantImages.menu.alt} width="800" height="1000" loading="lazy" draggable={false} />
            </div>
            <figcaption>Un anticipo del encuentro · Fotografía de inspiración</figcaption>
          </figure>
        </div>
      </section>

      {/* Chapter 02 — High-contrast terracotta statement + pausable tonal ribbon */}
      <section ref={chapterTwoRef} className={`terracotta-chapter reveal${chapterTwoVisible ? ' is-visible' : ''}`} aria-labelledby="table-chapter-title">
        <div className="terracotta-inner">
          <div className="terracotta-head">
            <p className="eyebrow terracotta-eyebrow">02 / La carta</p>
            <h2 id="table-chapter-title">Algo para ti,<br /><em>mucho para compartir.</em></h2>
          </div>
          <div className="terracotta-body">
            <p>Explora las categorías disponibles al momento y descubre cada plato antes de sentarte a la mesa.</p>
            {onNavigate && (
              <button className="button button-terracotta-cta" type="button" disabled={disabled}
                onClick={() => onNavigate('menu')}>
                <span>Explorar la carta</span>
                <svg className="btn-arrow" viewBox="0 0 16 16" aria-hidden="true"><path d="M3 8h10m-4-4 4 4-4 4" /></svg>
              </button>
            )}
          </div>
        </div>
        <div className="brand-ribbon" aria-hidden="true">
          <div className="brand-ribbon-track">
            <span>Superior Kitchen Essentials</span>
            <span className="ribbon-dot">◆</span>
            <span>Buenos encuentros · Buena mesa</span>
            <span className="ribbon-dot">◆</span>
            <span>Superior Kitchen Essentials</span>
            <span className="ribbon-dot">◆</span>
            <span>Sabores para compartir</span>
            <span className="ribbon-dot">◆</span>
            <span>Superior Kitchen Essentials</span>
            <span className="ribbon-dot">◆</span>
            <span>Buenos encuentros · Buena mesa</span>
            <span className="ribbon-dot">◆</span>
          </div>
        </div>
      </section>

      {/* Chapter 03 — Nocturnal espresso salon with subtle CSS parallax */}
      <section ref={chapterThreeRef} className={`atmosphere reveal${chapterThreeVisible ? ' is-visible' : ''}`} aria-labelledby="atmosphere-title">
        <div className="atmosphere-arc" aria-hidden="true" />
        <img className="atmosphere-image" src={restaurantImages.atmosphere.src} alt={restaurantImages.atmosphere.alt}
          width="1400" height="1000" loading="lazy" draggable={false} />
        <div className="atmosphere-stage">
          <p className="eyebrow atmosphere-eyebrow">03 / Tu mesa te espera</p>
          <h2 id="atmosphere-title">Quédate<br /><em>un momento.</em></h2>
          <p className="atmosphere-lead">Nosotros ponemos la mesa. Tú eliges el día, el horario y, si lo deseas, tus platos con anticipación.</p>
          {onNavigate && (
            <div className="atmosphere-actions">
              <button className="button button-light" type="button" disabled={disabled}
                onClick={() => onNavigate('reservation')}>
                <span>Reservar mesa</span>
                <svg className="btn-arrow" viewBox="0 0 16 16" aria-hidden="true"><path d="M3 8h10m-4-4 4 4-4 4" /></svg>
              </button>
            </div>
          )}
        </div>
        <p className="photo-disclaimer">Fotografías de inspiración · Imágenes temporales</p>
      </section>
    </>
  )
}
