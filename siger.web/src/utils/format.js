import { reservationSchedule } from '../config/reservationSlots'

// The API does not define a currency; preserve its amounts without inventing a currency.
const amountFormat = new Intl.NumberFormat('es', {
  minimumFractionDigits: 2, maximumFractionDigits: 2,
})

const dateFormat = new Intl.DateTimeFormat('es', {
  dateStyle: 'long', timeStyle: 'short', timeZone: reservationSchedule.timeZone,
})

const visitDateFormat = new Intl.DateTimeFormat('es', {
  dateStyle: 'long', timeZone: reservationSchedule.timeZone,
})

const visitTimeFormat = new Intl.DateTimeFormat('en-US', {
  hour: 'numeric', minute: '2-digit', hour12: true, timeZone: reservationSchedule.timeZone,
})

export const formatAmount = (amount) => amountFormat.format(amount)
export const formatDate = (value) => dateFormat.format(new Date(value))
export const formatVisitDate = (value) => visitDateFormat.format(new Date(value))
export const formatVisitTime = (value) => visitTimeFormat.format(new Date(value))

