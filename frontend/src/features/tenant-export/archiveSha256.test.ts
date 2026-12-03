// @vitest-environment node
import { expect, it, vi } from 'vitest'
import { ArchiveSha256 } from './archiveSha256'

it.each([0, 55, 56, 63, 64, 65, 127, 128, 129, 33 * 1024 * 1024])('matches native SHA-256 with %i bytes', async length => {
  const { createHash } = await vi.importActual<{ createHash: (algorithm: string) => { update: (bytes: Uint8Array) => unknown; digest: (encoding: 'hex') => string } }>('node:crypto')
  const native = createHash('sha256')
  const archive = new ArchiveSha256()
  const chunk = Uint8Array.from({ length: 1024 * 1024 - 11 }, (_, index) => index % 251)
  for (let offset = 0; offset < length; offset += chunk.length) {
    const part = chunk.subarray(0, Math.min(chunk.length, length - offset))
    native.update(part)
    archive.update(part)
  }
  expect(archive.digest()).toBe(native.digest('hex'))
})
