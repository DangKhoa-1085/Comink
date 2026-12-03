/**
 * Phát âm báo nhẹ bằng Web Audio API khi có tin nhắn đến (không cần file âm thanh ngoài).
 * Nếu trình duyệt chặn autoplay hoặc không hỗ trợ Web Audio thì bỏ qua êm.
 */

type AudioContextConstructor = typeof AudioContext

interface WindowWithWebkitAudio extends Window {
  webkitAudioContext?: AudioContextConstructor
}

let sharedAudioContext: AudioContext | null = null

function getAudioContext(): AudioContext | null {
  if (typeof window === 'undefined') {
    return null
  }

  const audioWindow = window as WindowWithWebkitAudio
  const AudioCtx = window.AudioContext ?? audioWindow.webkitAudioContext
  if (!AudioCtx) {
    return null
  }

  if (!sharedAudioContext || sharedAudioContext.state === 'closed') {
    sharedAudioContext = new AudioCtx()
  }

  return sharedAudioContext
}

/** Phát âm báo "Mộc Cầm Ấm" (G5 → C6 qua bộ lọc lowpass) khi có tin nhắn mới. */
export function playMessageAlertSound(): void {
  try {
    const ctx = getAudioContext()
    if (!ctx) {
      return
    }

    if (ctx.state === 'suspended') {
      void ctx.resume().catch(() => undefined)
    }

    const now = ctx.currentTime
    const filter = ctx.createBiquadFilter()
    filter.type = 'lowpass'
    filter.frequency.setValueAtTime(2400, now)
    filter.connect(ctx.destination)

    const notes: Array<{
      type: OscillatorType
      freq: number
      start: number
      duration: number
      peak: number
    }> = [
      { type: 'triangle', freq: 783.99, start: 0, duration: 0.13, peak: 0.12 },
      { type: 'sine', freq: 1046.5, start: 0.09, duration: 0.17, peak: 0.11 },
    ]

    for (const note of notes) {
      const osc = ctx.createOscillator()
      const gain = ctx.createGain()

      osc.type = note.type
      osc.frequency.setValueAtTime(note.freq, now + note.start)

      gain.gain.setValueAtTime(0.0001, now + note.start)
      gain.gain.exponentialRampToValueAtTime(note.peak, now + note.start + 0.012)
      gain.gain.exponentialRampToValueAtTime(0.0001, now + note.start + note.duration)

      osc.connect(gain)
      gain.connect(filter)

      osc.start(now + note.start)
      osc.stop(now + note.start + note.duration + 0.02)
    }
  } catch {
    // Trình duyệt có thể chặn phát âm thanh trước khi người dùng tương tác → bỏ qua.
  }
}
