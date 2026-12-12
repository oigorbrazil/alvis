// The agent id picks the colour and the face, here and in the Windows app (native-desktop/Controls.cs).
// Keep both lists and the hash identical, or the same agent changes face between devices.
const tones = ['#E39A7C', '#E0B65E', '#9CBD8E', '#7DB9B2', '#8FAEDD', '#B7A3DC', '#DD9BAE', '#C4B79C']
const marks = [
  'M6,8 L10.5,12 L6,16 M13.5,16 L18.5,16',
  'M5,8 L9.5,12 L5,16 M19,8 L14.5,12 L19,16',
  'M5,14 L8,10 L11,14 M13,14 L16,10 L19,14',
  'M5.5,12 L10,12 M14,12 L18.5,12',
  'M8,8.5 L8,15.5 M16,8.5 L16,15.5',
  'M8,8.5 L8,15.5 M13.5,13 L18.5,13'
]
export type AgentFace = { tone: string; mark: string }

function pick(id: string) {
  let hash = 0
  for (let index = 0; index < id.length; index += 1) hash = (Math.imul(hash, 31) + id.charCodeAt(index)) >>> 0
  return { tone: hash % tones.length, mark: Math.floor(hash / tones.length) % marks.length }
}

/** Inside a profile, a repeated colour moves to the next free one. */
export function assignFaces(ids: string[]): Map<string, AgentFace> {
  const used = new Set<number>()
  return new Map([...ids].sort().map((id) => {
    const face = pick(id)
    let { tone } = face
    if (used.size < tones.length) {
      while (used.has(tone)) tone = (tone + 1) % tones.length
      used.add(tone)
    }
    return [id, { tone: tones[tone], mark: marks[face.mark] }]
  }))
}

export function faceOf(id: string): AgentFace {
  const face = pick(id)
  return { tone: tones[face.tone], mark: marks[face.mark] }
}
