import { useEffect, useRef, useState } from 'react'

const DEFAULT_OPTIONS = { threshold: 0.14, rootMargin: '0px 0px -40px 0px' }

export function useScrollReveal(options = DEFAULT_OPTIONS) {
  const threshold = options.threshold ?? DEFAULT_OPTIONS.threshold
  const rootMargin = options.rootMargin ?? DEFAULT_OPTIONS.rootMargin
  const ref = useRef(null)
  const [visible, setVisible] = useState(() => {
    if (typeof window === 'undefined') return true
    if (typeof IntersectionObserver === 'undefined') return true
    return window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false
  })

  useEffect(() => {
    if (visible) return
    const node = ref.current
    if (!node || typeof IntersectionObserver === 'undefined') return
    const observer = new IntersectionObserver(([entry]) => {
      if (entry.isIntersecting) {
        setVisible(true)
        observer.disconnect()
      }
    }, { threshold, rootMargin })
    observer.observe(node)
    return () => observer.disconnect()
  }, [visible, threshold, rootMargin])

  return [ref, visible]
}
