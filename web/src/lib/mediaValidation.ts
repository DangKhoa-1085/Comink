/** Giới hạn, kiểm tra MIME/dung lượng và tiện ích định dạng cho Ảnh, Video và Tài liệu. */
import type { MediaResourceType } from '../api/types'

export const MAX_IMAGE_BYTES = 5 * 1024 * 1024 // 5 MB
export const MAX_VIDEO_BYTES = 250 * 1024 * 1024 // 250 MB
export const MAX_FILE_BYTES = 100 * 1024 * 1024 // 100 MB
export const MAX_USER_STORAGE_BYTES = 2 * 1024 * 1024 * 1024 // 2 GB

export const ALLOWED_IMAGE_MIME_TYPES = [
  'image/jpeg',
  'image/png',
  'image/webp',
  'image/gif',
] as const

export const ALLOWED_VIDEO_MIME_TYPES = [
  'video/mp4',
  'video/webm',
  'video/quicktime',
] as const

export const ALLOWED_FILE_MIME_TYPES = [
  'application/pdf',
  'application/msword',
  'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
  'application/vnd.ms-excel',
  'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  'application/vnd.ms-powerpoint',
  'application/vnd.openxmlformats-officedocument.presentationml.presentation',
  'text/plain',
  'application/zip',
  'application/x-zip-compressed',
] as const

export const ACCEPT_IMAGE = ALLOWED_IMAGE_MIME_TYPES.join(',')
export const ACCEPT_VIDEO = ALLOWED_VIDEO_MIME_TYPES.join(',')
export const ACCEPT_FILE = [
  ...ALLOWED_FILE_MIME_TYPES,
  '.pdf',
  '.doc',
  '.docx',
  '.xls',
  '.xlsx',
  '.ppt',
  '.pptx',
  '.txt',
  '.zip',
].join(',')

const EXTENSION_MIME_FALLBACK: Record<string, string> = {
  jpg: 'image/jpeg',
  jpeg: 'image/jpeg',
  png: 'image/png',
  webp: 'image/webp',
  gif: 'image/gif',
  mp4: 'video/mp4',
  webm: 'video/webm',
  mov: 'video/quicktime',
  pdf: 'application/pdf',
  doc: 'application/msword',
  docx: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
  xls: 'application/vnd.ms-excel',
  xlsx: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
  ppt: 'application/vnd.ms-powerpoint',
  pptx: 'application/vnd.openxmlformats-officedocument.presentationml.presentation',
  txt: 'text/plain',
  zip: 'application/zip',
}

/** Chuẩn hóa MIME type trên trình duyệt Windows (cắt `; charset=...`, alias & fallback đuôi tệp). */
export function resolveFileMimeType(file: File): string {
  const raw = file.type.split(';', 1)[0]?.trim().toLowerCase() ?? ''
  const canonical =
    raw === 'application/x-pdf'
      ? 'application/pdf'
      : raw === 'application/x-zip' || raw === 'application/x-zip-compressed'
        ? 'application/zip'
        : raw === 'image/jpg'
          ? 'image/jpeg'
          : raw

  if (canonical.length > 0 && detectMediaKind(canonical) !== null) {
    return canonical
  }

  const ext = file.name.split('.').pop()?.toLowerCase() ?? ''
  const mapped = EXTENSION_MIME_FALLBACK[ext]
  if (
    mapped &&
    (canonical.length === 0 ||
      canonical === 'application/octet-stream' ||
      canonical.includes('wps') ||
      canonical.includes('word') ||
      canonical.includes('excel') ||
      canonical.includes('powerpoint') ||
      canonical.includes('pdf') ||
      canonical.includes('zip'))
  ) {
    return mapped
  }

  return canonical
}

export function detectMediaKind(mimeType: string): MediaResourceType | null {
  const normalized = mimeType.toLowerCase()
  if ((ALLOWED_IMAGE_MIME_TYPES as readonly string[]).includes(normalized)) {
    return 'Image'
  }
  if ((ALLOWED_VIDEO_MIME_TYPES as readonly string[]).includes(normalized)) {
    return 'Video'
  }
  if ((ALLOWED_FILE_MIME_TYPES as readonly string[]).includes(normalized)) {
    return 'File'
  }
  return null
}

export type MediaValidationResult =
  | { ok: true; kind: MediaResourceType; mimeType: string }
  | { ok: false; errorKey: string }

/** Kiểm tra loại tệp và dung lượng trước khi upload lên server/Cloudinary. */
export function validateMediaFile(
  file: File,
  allowedKinds: readonly MediaResourceType[],
): MediaValidationResult {
  const mimeType = resolveFileMimeType(file)
  const kind = detectMediaKind(mimeType)

  if (!kind || !allowedKinds.includes(kind)) {
    if (allowedKinds.length === 1 && allowedKinds[0] === 'Image') {
      return { ok: false, errorKey: 'social.bad_type' }
    }
    if (allowedKinds.length === 1 && allowedKinds[0] === 'Video') {
      return { ok: false, errorKey: 'media.bad_type_video' }
    }
    if (allowedKinds.length === 1 && allowedKinds[0] === 'File') {
      return { ok: false, errorKey: 'media.bad_type_file' }
    }
    return { ok: false, errorKey: 'media.bad_type_image_or_video' }
  }

  if (file.size <= 0) {
    return { ok: false, errorKey: 'errors.VALIDATION_FAILED' }
  }

  if (kind === 'Image' && file.size > MAX_IMAGE_BYTES) {
    return { ok: false, errorKey: 'social.too_large_image' }
  }
  if (kind === 'Video' && file.size > MAX_VIDEO_BYTES) {
    return { ok: false, errorKey: 'media.too_large_video' }
  }
  if (kind === 'File' && file.size > MAX_FILE_BYTES) {
    return { ok: false, errorKey: 'media.too_large_file' }
  }

  return { ok: true, kind, mimeType }
}

/** Định dạng kích thước tệp dễ đọc (B, KB, MB, GB). */
export function formatFileSize(bytes: number): string {
  if (!Number.isFinite(bytes) || bytes <= 0) {
    return '0 B'
  }
  const units = ['B', 'KB', 'MB', 'GB']
  const exponent = Math.min(Math.floor(Math.log(bytes) / Math.log(1024)), units.length - 1)
  const value = bytes / 1024 ** exponent
  return `${exponent === 0 ? Math.round(value) : value.toFixed(value >= 100 ? 0 : 1)} ${units[exponent]}`
}

/** Định dạng thời lượng video thành `mm:ss` hoặc `hh:mm:ss`. */
export function formatDuration(seconds: number | null | undefined): string | null {
  if (seconds === null || seconds === undefined || !Number.isFinite(seconds) || seconds < 0) {
    return null
  }
  const total = Math.floor(seconds)
  const hrs = Math.floor(total / 3600)
  const mins = Math.floor((total % 3600) / 60)
  const secs = total % 60
  if (hrs > 0) {
    return `${hrs}:${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`
  }
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`
}

export interface FileBadgeInfo {
  label: string
  badgeClass: string
}

/** Nhãn màu nhận diện nhanh định dạng tài liệu (PDF, DOCX, XLSX, PPTX, TXT, ZIP). */
export function getFileBadge(
  filename?: string | null,
  mimeType?: string | null,
): FileBadgeInfo {
  const ext = filename?.split('.').pop()?.toLowerCase() ?? ''
  const mime = mimeType?.toLowerCase() ?? ''

  if (ext === 'pdf' || mime === 'application/pdf') {
    return {
      label: 'PDF',
      badgeClass: 'bg-rose-100 text-rose-700 dark:bg-rose-500/20 dark:text-rose-300',
    }
  }
  if (ext === 'doc' || ext === 'docx' || mime.includes('word')) {
    return {
      label: ext === 'doc' ? 'DOC' : 'DOCX',
      badgeClass: 'bg-sky-100 text-sky-700 dark:bg-sky-500/20 dark:text-sky-300',
    }
  }
  if (ext === 'xls' || ext === 'xlsx' || mime.includes('excel') || mime.includes('spreadsheet')) {
    return {
      label: ext === 'xls' ? 'XLS' : 'XLSX',
      badgeClass: 'bg-emerald-100 text-emerald-700 dark:bg-emerald-500/20 dark:text-emerald-300',
    }
  }
  if (ext === 'ppt' || ext === 'pptx' || mime.includes('powerpoint') || mime.includes('presentation')) {
    return {
      label: ext === 'ppt' ? 'PPT' : 'PPTX',
      badgeClass: 'bg-amber-100 text-amber-700 dark:bg-amber-500/20 dark:text-amber-300',
    }
  }
  if (ext === 'zip' || mime.includes('zip')) {
    return {
      label: 'ZIP',
      badgeClass: 'bg-violet-100 text-violet-700 dark:bg-violet-500/20 dark:text-violet-300',
    }
  }
  if (ext === 'txt' || mime === 'text/plain') {
    return {
      label: 'TXT',
      badgeClass: 'bg-slate-200 text-slate-700 dark:bg-slate-700 dark:text-slate-200',
    }
  }
  return {
    label: ext ? ext.slice(0, 4).toUpperCase() : 'FILE',
    badgeClass: 'bg-slate-200 text-slate-700 dark:bg-slate-700 dark:text-slate-200',
  }
}

export function isPdfFile(filename?: string | null, mimeType?: string | null): boolean {
  const mime = mimeType?.toLowerCase() ?? ''
  const name = filename?.toLowerCase() ?? ''
  return mime === 'application/pdf' || name.endsWith('.pdf')
}

/** Tạo URL ảnh poster tự động từ video Cloudinary bằng cách đổi phần mở rộng sang `.jpg`. */
export function deriveCloudinaryVideoThumbnail(secureUrl: string): string | null {
  if (!secureUrl.includes('res.cloudinary.com') || !secureUrl.includes('/video/upload/')) {
    return null
  }
  return secureUrl.replace(/\.(mp4|webm|mov)(\?.*)?$/i, '.jpg')
}

/** Tải tệp về máy; nếu CORS chặn fetch blob thì mở tab tải mới làm dự phòng. */
export async function triggerFileDownload(url: string, filename?: string | null): Promise<void> {
  const cleanName = filename?.trim() || 'download'
  try {
    const response = await fetch(url)
    if (!response.ok) {
      throw new Error('Download failed')
    }
    const blob = await response.blob()
    const blobUrl = URL.createObjectURL(blob)
    const link = document.createElement('a')
    link.href = blobUrl
    link.download = cleanName
    document.body.appendChild(link)
    link.click()
    link.remove()
    setTimeout(() => URL.revokeObjectURL(blobUrl), 2000)
  } catch {
    const link = document.createElement('a')
    link.href = url
    link.target = '_blank'
    link.rel = 'noopener noreferrer'
    link.download = cleanName
    document.body.appendChild(link)
    link.click()
    link.remove()
  }
}
