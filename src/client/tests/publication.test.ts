import assert from 'node:assert/strict'
import test from 'node:test'
import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { PublishButton } from '../src/modules/content/components/PublishButton.tsx'

test('one publication action targets the selected version or withdraws its publication', () => {
  for (const [version, publishedVersion, label, request] of [
    ['2', null, 'Опубликовать', '2'],
    ['2', '1', 'Опубликовать', '2'],
    ['1', '2', 'Опубликовать', '1'],
    ['2', '2', 'Снять с публикации', null],
  ] as const) {
    const requests: (string | null)[] = []
    const props = { version, publishedVersion, onChange: (value: string | null) => requests.push(value) }
    const html = renderToStaticMarkup(createElement(PublishButton, props))
    assert.equal(html, '<button type="button" class="content-action">' + label + '</button>')
    const element = PublishButton(props)
    element.props.onClick()
    assert.deepEqual(requests, [request])
  }
})

test('publication respects loading, dirty drafts and pending requests', () => {
  const clean = { version: '1', publishedVersion: '1', onChange: () => assert.fail() }
  for (const state of [{version: null}, {dirty: true}, {disabled: true}]) {
    const html = renderToStaticMarkup(createElement(PublishButton, { ...clean, ...state }))
    assert.match(html, /disabled=""/)
  }
})
