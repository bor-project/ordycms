import { isDeepStrictEqual } from 'node:util'

const widget = {
  kind: 'widget', children: [], regions: [], conditions: [], min: 0, max: 0, allowLayout: false, isPrivate: false,
}

const carousel = {
  ...widget, code: 'carousel', name: 'Карусель',
  fields: [
    {
      code: 'animation', name: 'Тип анимации', kind: 'options', required: true, appearance: 'select',
      pairs: [['Сдвиг', 'slide'], ['Затухание', 'fade'], ['Без анимации', 'none']], initial: 'slide',
    },
    {
      code: 'duration_ms', name: 'Длительность анимации, мс', kind: 'number', required: true,
      format: 'int', min: '0', max: '3000', initial: '400',
    },
    {
      code: 'interval_ms', name: 'Интервал смены слайдов, мс', kind: 'number', required: true,
      format: 'int', min: '1000', max: '120000', initial: '5000',
    },
  ],
}

function slide(parentId) {
  return {
    ...widget, code: 'carousel_slide', name: 'Слайд', isPrivate: true, allowedParents: [parentId],
    fields: [
      { code: 'image', name: 'Изображение', kind: 'media', required: true, mediaTypes: ['image'] },
      { code: 'title', name: 'Заголовок', kind: 'text', format: 'short', autocomplete: 'off' },
      { code: 'subtitle', name: 'Вторичный текст', kind: 'text', format: 'long', autocomplete: 'off' },
    ],
  }
}

function withSlides(slideId) {
  return {
    ...carousel,
    regions: [{
      code: 'slides', name: 'Слайды', width: 12, min: 1, max: 50,
      children: [{ publicId: slideId, version: '1', required: true, unique: false }],
    }],
  }
}

function definition(blueprint) {
  return {
    ...blueprint,
    fields: blueprint.fields.map(field => Object.fromEntries(
      Object.entries(field).filter(([key, value]) => value !== false && !(key === 'level' && value === 3)),
    )),
    regions: blueprint.regions.map(region => ({
      ...region,
      children: region.children.map(({ typeCode, target, ...pin }) => pin),
    })),
  }
}

async function install(origin) {
  const base = new URL('/api/content/', origin)
  async function request(path, body) {
    const response = await fetch(new URL(path, base), {
      signal: AbortSignal.timeout(30000),
      redirect: 'error',
      ...(body && { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }),
    })
    const data = await response.json()
    if (!response.ok) {
      throw new Error(`${path} (HTTP ${response.status}). ${data.detail ?? data.title ?? 'Проверьте журнал API.'}`)
    }
    return data
  }

  async function check(row, expected, version) {
    const model = await request(`models/${row.publicId}/versions/${row.latestVersion}`)
    const selected = row.activeVersion === version || (row.activeVersion === null && row.activeSequence === '0')
    if (row.latestVersion !== version || !selected || !model.designer?.blueprint
      || !isDeepStrictEqual(definition(model.designer.blueprint), expected)) {
      throw new Error(`Тип «${row.code}» уже изменён. Проверьте его состав и публикацию в каталоге виджетов.`)
    }
  }

  async function create(blueprint) {
    const model = await request('blueprints', blueprint)
    return { publicId: model.modelPublicId, latestVersion: model.version, activeSequence: '0', activeVersion: null }
  }

  async function publish(row) {
    if (row.activeVersion === row.latestVersion) return
    await request(`models/${row.publicId}/activations`, {
      version: row.latestVersion, expectedSequence: row.activeSequence,
    })
  }

  const catalog = await request('blueprints?kind=widget')
  let parent = catalog.find(row => row.code === 'carousel')
  let child = catalog.find(row => row.code === 'carousel_slide')
  if ((!parent && child) || (parent?.latestVersion === '2' && !child)) {
    throw new Error('В каталоге уже есть другой тип с тем же кодом. Проверьте carousel и carousel_slide.')
  }
  if (parent) {
    if (parent.latestVersion === '1') {
      if (parent.activeVersion) throw new Error('Тип carousel уже опубликован без списка слайдов.')
      await check(parent, carousel, '1')
    } else {
      await check(parent, withSlides(child?.publicId), '2')
    }
  }
  if (child) await check(child, slide(parent.publicId), '1')

  parent ??= await create(carousel)
  child ??= await create(slide(parent.publicId))
  await publish(child)
  if (parent.latestVersion === '1') {
    const updated = await request(`blueprints/${parent.publicId}/versions`, {
      baseVersion: '1', expectedLatestVersion: '1', blueprint: withSlides(child.publicId),
    })
    parent.latestVersion = updated.version
  }
  await publish(parent)
  for (const row of [parent, child]) {
    const result = await request(`models/${row.publicId}`)
    if (result.activeVersion !== row.latestVersion || result.latestVersion !== row.latestVersion) {
      throw new Error('Пока шла установка, состав или публикация изменились. Проверьте версии виджетов.')
    }
    console.log(`${result.code} v${result.activeVersion} ${row.publicId}`)
  }
}

try {
  if (process.argv.length !== 3) throw new Error('Запуск: node src/misc/scripts/install-carousel.mjs http://127.0.0.1:5943')
  await install(process.argv[2])
} catch (error) {
  console.error(error.message)
  process.exitCode = 1
}
