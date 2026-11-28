export interface ExactNumber {
  negative: boolean
  digits: string
  power: bigint
}

const syntax = /^-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?$/
const decimalMaximum = '79228162514264337593543950335'

export function parseExactNumber(value: string): ExactNumber | null {
  if (!syntax.test(value)) return null
  const negative = value.startsWith('-')
  const unsigned = negative ? value.slice(1) : value
  const parts = unsigned.split(/[eE]/)
  const fraction = parts[0].includes('.') ? parts[0].length - parts[0].indexOf('.') - 1 : 0
  const allDigits = parts[0].replace('.', '').replace(/^0+/, '')
  if (allDigits.length === 0) return { negative: false, digits: '0', power: 0n }
  if (parts[1] && parts[1].replace(/^[+-]?0*/, '').length > 10) return null
  const exponent = parts[1] ? BigInt(parts[1]) : 0n
  if (exponent < -2147483648n || exponent > 2147483647n) return null
  const digits = allDigits.replace(/0+$/, '')
  return { negative, digits, power: exponent - BigInt(fraction) + BigInt(allDigits.length - digits.length) }
}

export function compareExactNumbers(left: string, right: string): -1 | 0 | 1 | null {
  const a = parseExactNumber(left)
  const b = parseExactNumber(right)
  if (!a || !b) return null
  if (a.negative !== b.negative) return a.negative ? -1 : 1
  const sign = a.negative ? -1 : 1
  if (a.digits === '0' || b.digits === '0') {
    if (a.digits === b.digits) return 0
    return (a.digits === '0' ? -sign : sign) as -1 | 1
  }
  const aOrder = BigInt(a.digits.length) + a.power
  const bOrder = BigInt(b.digits.length) + b.power
  if (aOrder !== bOrder) return (aOrder < bOrder ? -sign : sign) as -1 | 1
  const width = Math.max(a.digits.length, b.digits.length)
  const aDigits = a.digits.padEnd(width, '0')
  const bDigits = b.digits.padEnd(width, '0')
  if (aDigits === bDigits) return 0
  return (aDigits < bDigits ? -sign : sign) as -1 | 1
}

export function isInt64(value: string): boolean {
  const parsed = parseExactNumber(value)
  return parsed !== null && parsed.power >= 0n
    && compareExactNumbers(value, '-9223372036854775808') !== -1
    && compareExactNumbers(value, '9223372036854775807') !== 1
}

export function isSupportedDecimal(value: string): boolean {
  const parsed = parseExactNumber(value)
  if (!parsed) return false
  if (parsed.digits === '0') return true
  if (parsed.power < -28n || parsed.digits.length > 29 || BigInt(parsed.digits.length) + parsed.power > 29n) return false
  let digits = parsed.digits
  let power = parsed.power
  while (power > 0n) {
    digits += '0'
    power--
  }
  return digits.length < decimalMaximum.length || (digits.length === decimalMaximum.length && digits <= decimalMaximum)
}

export function isExactMultiple(value: string, argument: string): boolean {
  const a = parseExactNumber(value)
  const b = parseExactNumber(argument)
  if (!a || !b || b.negative || b.digits === '0') return false
  if (a.digits === '0') return true
  const power = a.power - b.power
  if (power < 0n) return false
  const divisor = BigInt(b.digits)
  let factor = 10n % divisor
  let exponent = power
  let multiplier = 1n % divisor
  while (exponent > 0n) {
    if (exponent % 2n === 1n) multiplier = multiplier * factor % divisor
    factor = factor * factor % divisor
    exponent /= 2n
  }
  return BigInt(a.digits) % divisor * multiplier % divisor === 0n
}
