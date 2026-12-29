self.onmessage = ({ data }: MessageEvent<{ pattern: string; value: string }>) => {
  try {
    const matches = new RegExp(data.pattern, 'u').test(data.value)
    self.postMessage(matches ? '' : 'Значение не соответствует шаблону.')
  } catch {
    self.postMessage('Браузер не распознал регулярное выражение.')
  }
}
