// Incremental SHA-256 for export integrity. Web Crypto verifies individual parts independently.
const roundConstants = new Uint32Array([
  0x428a2f98, 0x71374491, 0xb5c0fbcf, 0xe9b5dba5, 0x3956c25b, 0x59f111f1, 0x923f82a4, 0xab1c5ed5,
  0xd807aa98, 0x12835b01, 0x243185be, 0x550c7dc3, 0x72be5d74, 0x80deb1fe, 0x9bdc06a7, 0xc19bf174,
  0xe49b69c1, 0xefbe4786, 0x0fc19dc6, 0x240ca1cc, 0x2de92c6f, 0x4a7484aa, 0x5cb0a9dc, 0x76f988da,
  0x983e5152, 0xa831c66d, 0xb00327c8, 0xbf597fc7, 0xc6e00bf3, 0xd5a79147, 0x06ca6351, 0x14292967,
  0x27b70a85, 0x2e1b2138, 0x4d2c6dfc, 0x53380d13, 0x650a7354, 0x766a0abb, 0x81c2c92e, 0x92722c85,
  0xa2bfe8a1, 0xa81a664b, 0xc24b8b70, 0xc76c51a3, 0xd192e819, 0xd6990624, 0xf40e3585, 0x106aa070,
  0x19a4c116, 0x1e376c08, 0x2748774c, 0x34b0bcb5, 0x391c0cb3, 0x4ed8aa4a, 0x5b9cca4f, 0x682e6ff3,
  0x748f82ee, 0x78a5636f, 0x84c87814, 0x8cc70208, 0x90befffa, 0xa4506ceb, 0xbef9a3f7, 0xc67178f2,
])
const rotate = (value: number, bits: number) => (value >>> bits) | (value << (32 - bits))

export class ArchiveSha256 {
  private state = new Uint32Array([0x6a09e667, 0xbb67ae85, 0x3c6ef372, 0xa54ff53a, 0x510e527f, 0x9b05688c, 0x1f83d9ab, 0x5be0cd19])
  private words = new Uint32Array(64)
  private rest = new Uint8Array(64)
  private length = 0
  private used = 0
  private complete = false

  update(bytes: Uint8Array) {
    if (this.complete) throw new Error('SHA-256 already finalized')
    this.length += bytes.length
    let offset = 0
    if (this.used) {
      offset = Math.min(64 - this.used, bytes.length)
      this.rest.set(bytes.subarray(0, offset), this.used)
      this.used += offset
      if (this.used < 64) return
      this.compress(new DataView(this.rest.buffer), 0)
    }
    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength)
    for (; offset + 64 <= bytes.length; offset += 64) this.compress(view, offset)
    this.used = bytes.length - offset
    this.rest.set(bytes.subarray(offset), 0)
  }

  digest() {
    if (this.complete) throw new Error('SHA-256 already finalized')
    this.complete = true
    const block = new DataView(this.rest.buffer)
    this.rest[this.used++] = 0x80
    this.rest.fill(0, this.used)
    if (this.used > 56) {
      this.compress(block, 0)
      this.rest.fill(0)
    }
    block.setBigUint64(56, BigInt(this.length) * 8n)
    this.compress(block, 0)
    return Array.from(this.state, word => word.toString(16).padStart(8, '0')).join('')
  }

  private compress(view: DataView, offset: number) {
    const words = this.words
    for (let index = 0; index < 16; index++) words[index] = view.getUint32(offset + index * 4)
    for (let index = 16; index < 64; index++) {
      const x = words[index - 15]!
      const y = words[index - 2]!
      words[index] = words[index - 16]! + (rotate(x, 7) ^ rotate(x, 18) ^ (x >>> 3)) +
        words[index - 7]! + (rotate(y, 17) ^ rotate(y, 19) ^ (y >>> 10))
    }
    const state = this.state
    let a = state[0]!, b = state[1]!, c = state[2]!, d = state[3]!
    let e = state[4]!, f = state[5]!, g = state[6]!, h = state[7]!
    for (let index = 0; index < 64; index++) {
      const choice = (e & f) ^ (~e & g)
      const majority = (a & b) ^ (a & c) ^ (b & c)
      const next = (h + (rotate(e, 6) ^ rotate(e, 11) ^ rotate(e, 25)) + choice + roundConstants[index]! + words[index]!) | 0
      const carry = (rotate(a, 2) ^ rotate(a, 13) ^ rotate(a, 22)) + majority
      h = g; g = f; f = e; e = (d + next) | 0
      d = c; c = b; b = a; a = (next + carry) | 0
    }
    state[0] = state[0]! + a; state[1] = state[1]! + b; state[2] = state[2]! + c; state[3] = state[3]! + d
    state[4] = state[4]! + e; state[5] = state[5]! + f; state[6] = state[6]! + g; state[7] = state[7]! + h
  }
}
