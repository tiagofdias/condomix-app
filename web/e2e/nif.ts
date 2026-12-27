/** A valid number for a company that is not registered yet. */
export function newNif() {
  const digits = '5' + String(Date.now()).slice(-7)
  const rest = [...digits].reduce((sum, d, i) => sum + Number(d) * (9 - i), 0) % 11
  return digits + (rest < 2 ? 0 : 11 - rest)
}
