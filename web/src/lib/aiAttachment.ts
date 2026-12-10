/** Giới hạn dung lượng tối đa cho mỗi tệp gửi AI đọc (10 MB). */
export const AI_ATTACHMENT_MAX_BYTES = 10 * 1024 * 1024

const ALLOWED_EXTENSIONS = [
  '.png',
  '.jpg',
  '.jpeg',
  '.webp',
  '.gif',
  '.pdf',
  '.docx',
  '.xlsx',
  '.txt',
  '.md',
  '.csv',
  '.tsv',
  '.json',
  '.xml',
  '.yaml',
  '.yml',
  '.log',
  '.cs',
  '.ts',
  '.tsx',
  '.js',
  '.jsx',
  '.py',
  '.java',
  '.c',
  '.cpp',
  '.h',
  '.sql',
  '.html',
  '.css',
] as const

export const AI_ATTACHMENT_ACCEPT = ALLOWED_EXTENSIONS.join(',')

export type AiAttachmentValidationError = 'too_large' | 'unsupported'

/** Kiểm tra kích thước và đuôi tệp phía client trước khi gửi lên backend cho AI đọc. */
export function validateAiAttachment(file: File): AiAttachmentValidationError | null {
  if (file.size <= 0) {
    return 'unsupported'
  }
  if (file.size > AI_ATTACHMENT_MAX_BYTES) {
    return 'too_large'
  }

  const dotIdx = file.name.lastIndexOf('.')
  if (dotIdx < 0) {
    return 'unsupported'
  }

  const ext = file.name.slice(dotIdx).toLowerCase()
  return (ALLOWED_EXTENSIONS as readonly string[]).includes(ext) ? null : 'unsupported'
}
