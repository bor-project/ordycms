import test from 'node:test'
import assert from 'node:assert/strict'
import { accepts, allowedKinds, canPick, fileIssue, folderContents, folderIndex, folderNameIssue, imageSources,
  kinds, mediaAddress, mediaScope, publication, selectFile, uploadIssue } from '../src/modules/media/model.ts'
import type { Media } from '../src/modules/media/model.ts'
import { assignMedia, selectedMedia } from '../src/modules/content/components/media-draft.ts'
import type { ArrayDraft, ScalarDraft } from '../src/modules/content/contracts.ts'
import { toValueInput } from '../src/modules/content/draft.ts'
import { fieldTypeIssue } from '../src/modules/content/builder/field-controls.ts'
import { newBlueprint, newField, toBlueprint } from '../src/modules/content/builder/model.ts'
import { fieldType } from './field-type.fixture.ts'

const key = 'b7a427ed-cc58-414b-9f31-c175a27a72c9'
const next = '40cc5c3a-d49b-4bc4-be9e-6ed633fab09d'
const item: Media = {
  publicId: key, version: '2', latestVersion: '3', publishedVersion: '2', sequence: '4',
  name: 'Море', alt: '', fileName: 'sea.jpeg', kind: 'image', mimeType: 'image/jpeg',
  folderId: null, placement: '1',
  size: 2_097_152, url: '/api/media/' + key + '/file', createdAt: '2026-12-30T00:00:00Z',
}

const root = { publicId: 'album', parentId: null, name: 'Журнал', version: '2' }
const edition = { publicId: 'edition', parentId: 'album', name: 'Номер 2', version: '1' }
const cover = { publicId: 'cover', parentId: 'edition', name: 'Обложки', version: '1' }
const summer = { publicId: 'summer', parentId: 'album', name: 'Номер 10', version: '1' }
const folders = [cover, summer, root, edition]

test('media paths follow nested folders and exclude descendants from move destinations', () => {
  const index = folderIndex(folders)
  assert.deepEqual(index.trail(null), [])
  assert.deepEqual(index.trail('missing'), [])
  assert.deepEqual(index.trail('cover'), [root, edition, cover])
  assert.deepEqual(index.destinations('album'), [])
  assert.deepEqual(index.destinations('edition'), [
    { id: 'album', label: 'Журнал' },
    { id: 'summer', label: 'Журнал / Номер 10' },
  ])
  assert.equal(index.destinations().length, folders.length)
})

test('media folder listings show direct children and use global search only from the root', () => {
  assert.deepEqual(folderContents(folders, null, ''), [root])
  assert.deepEqual(folderContents(folders, 'album', ''), [edition, summer])
  assert.deepEqual(folderContents(folders, null, ' ОБЛОЖ '), [cover])
  assert.deepEqual(folderContents(folders, 'album', 'Обложки'), [])
  assert.equal(mediaScope(null, ' '), 'root')
  assert.equal(mediaScope(null, 'обложка'), undefined)
  assert.equal(mediaScope('album', ''), 'album')
  assert.equal(mediaScope('album', 'обложка'), 'album')
})

test('folder names reject paths, reserved names and empty values', () => {
  for (const name of ['', ' ', ' . ', '..', 'a/b', 'a\\b', 'я'.repeat(161)]) {
    assert.ok(folderNameIssue(name))
  }
  assert.equal(folderNameIssue('Статьи. Зима'), '')
  assert.equal(folderNameIssue('я'.repeat(160)), '')
})

test('media editing and version changes keep folder and search state without changing the source URL', () => {
  const browse = new URLSearchParams({ folder: 'edition', q: 'Обложка', kind: 'image' })
  const file = { ...item, folderId: 'edition' }
  const link = mediaAddress(file, browse)
  assert.equal(link, '/media?' + browse + '&file=' + key + '&version=2')
  const opened = new URLSearchParams(link.split('?')[1])
  assert.equal(mediaAddress({ ...file, version: '1' }, opened), '/media?' + browse + '&file=' + key + '&version=1')
  assert.equal(mediaAddress(undefined, opened), '/media?' + browse)
  assert.equal(opened.get('version'), '2')
  assert.equal(browse.has('file'), false)
})

test('published images use card and icon sizes without changing the original link', () => {
  const url = '/api/media/' + key + '/file'
  assert.deepEqual(imageSources(item.url, 'card'), {
    src: url + '?width=256&format=webp&quality=82',
    srcSet: url + '?width=256&format=webp&quality=82 1x, ' + url + '?width=512&format=webp&quality=82 2x',
  })
  assert.equal(imageSources(item.url, 'icon').src, url + '?width=64&format=webp&quality=82')
  assert.equal(item.url, url)
})

test('image previews keep the requested version and fall back without a variant srcSet', () => {
  const url = 'https://cms.example.org/api/media/' + key + '/versions/3/preview'
  const preview = imageSources(url, 'preview')
  assert.equal(preview.src, url + '?width=720&format=webp&quality=82')
  assert.ok(preview.srcSet?.includes(url + '?width=1440&format=webp&quality=82 2x'))
  assert.deepEqual(imageSources(url, 'preview', true), { src: url })
})

test('media formats and MiB limits apply to new files and existing selections', () => {
  const limits = { mediaTypes: ['image', 'audio'], maxSizeMb: '2' }
  assert.deepEqual(allowedKinds({ mediaTypes: [] }), kinds)
  assert.equal(accepts(limits), '.jpg,.jpeg,.png,.gif,.webp,.mp3,.wav')
  assert.equal(fileIssue({ name: 'a.JPEG', size: item.size }, limits), '')
  assert.ok(fileIssue({ name: 'a.jpeg', size: item.size + 1 }, limits))
  assert.ok(fileIssue({ name: 'a.jpeg', size: 0 }, limits))
  assert.ok(fileIssue({ name: 'a.jpeg.pdf', size: 10 }, limits))
  assert.ok(fileIssue({ name: 'a.php', size: 10 }, {}))
  assert.ok(canPick(item, limits))
  assert.ok(!canPick({ ...item, size: item.size + 1 }, limits))
  assert.ok(!canPick({ ...item, kind: 'video' }, limits))
  assert.ok(!canPick({ ...item, publishedVersion: null }, limits))
  assert.ok(!canPick({ ...item, version: '3' }, limits))
})

test('media uploads only accept one valid file per draft', () => {
  const valid = { name: 'cover.webp', size: 26 }
  assert.equal(uploadIssue([valid], {}), '')
  assert.ok(uploadIssue([], {}))
  assert.ok(uploadIssue([valid, valid], {}))
  assert.ok(uploadIssue([valid], { mediaTypes: ['video'] }))
  assert.ok(uploadIssue([{ name: 'cover.gif', size: 20 * 1_048_576 + 1 }], {}))
})

test('media publication targets one version and checks the latest sequence', () => {
  assert.deepEqual(publication(item), { version: null, expectedSequence: '4' })
  assert.deepEqual(publication({ ...item, version: '1' }), { version: '1', expectedSequence: '4' })
  assert.equal(mediaAddress(item), '/media?file=' + key + '&version=2')
})

test('media picker replaces single values and toggles distinct files within limits', () => {
  assert.deepEqual(selectFile([key], next, {}), [next])
  const limits = { many: true, manyMax: '2' }
  const both = selectFile([key], next, limits)
  assert.deepEqual(both, [key, next])
  assert.deepEqual(selectFile(both, 'third', limits), both)
  assert.deepEqual(selectFile(both, key, limits), [next])
})

test('media selections serialize as public IDs, reusing unchanged content items', () => {
  const original: ScalarDraft = { kind: 'text', typeId: '5', sourceId: '6', value: key }
  const changed = assignMedia(original, [next])
  assert.deepEqual(selectedMedia(changed), [next])
  assert.deepEqual(toValueInput(changed), { value: next })
  const array: ArrayDraft = { kind: 'array', typeId: '3', sourceId: '4', items: [original] }
  const two = assignMedia(array, [next, key], '5')
  assert.deepEqual(selectedMedia(two), [next, key])
  assert.deepEqual(toValueInput(two), { items: [{ value: next }, { reuseValueId: '6' }] })
  assert.deepEqual(toValueInput(assignMedia(two, [key], '5')), { reuseValueId: '4' })
  assert.deepEqual(selectedMedia(undefined), [])
  assert.deepEqual(selectedMedia(assignMedia(original, [])), [])
})

test('media controls use server options and preserve field limits in blueprints', () => {
  const type = fieldType('media', [
    { key: 'mediaTypes', editor: 'multiselect', label: 'Форматы', tab: 'basic', order: 30,
      choices: kinds.map(value => ({ value, label: value })) },
    { key: 'maxSizeMb', editor: 'number', label: 'Размер', tab: 'basic', order: 40, min: 1, max: 20 },
  ])
  assert.equal(fieldTypeIssue(type), '')
  const draft = newBlueprint('widget')
  const field = newField(type)
  assert.deepEqual(field.mediaTypes, kinds)
  draft.fields = [{ ...field, name: 'Снимок', code: 'photo', mediaTypes: ['image'], maxSizeMb: '4' }]
  assert.deepEqual(toBlueprint(draft, [type]).fields, draft.fields)
  type.controls.find(control => control.key === 'mediaTypes')!.choices = []
  assert.ok(fieldTypeIssue(type))
})
