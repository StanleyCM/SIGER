import { useState } from 'react'

export default function ProductImage({ src, name }) {
  const [failedSource, setFailedSource] = useState(null)
  if (!src || src === failedSource) return null
  return (
    <div className="dish-card-media">
      <img className="dish-card-photo" src={src} alt={name} width="640" height="480"
        loading="lazy" decoding="async" draggable={false} onError={() => setFailedSource(src)} />
    </div>
  )
}
