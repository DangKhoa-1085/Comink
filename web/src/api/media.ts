/**
 * Gọi API media — `/api/media` (docs/05_api_contract.md mục 7.6).
 *
 * - Có khoá Cloudinary: xin chữ ký rồi **tải trực tiếp** lên Cloudinary (không gửi token của Comink đi).
 * - Dev không có khoá: backend cấp endpoint `/api/media/local-upload`, tải tệp lên backend.
 */
import axios from 'axios'
import { http } from '../lib/http'
import {
  deriveCloudinaryVideoThumbnail,
  detectMediaKind,
  resolveFileMimeType,
} from '../lib/mediaValidation'
import type {
  LocalUploadResult,
  MediaAsset,
  MediaResourceType,
  MediaSignature,
  MediaUsage,
  MyMediaItem,
  PagedResult,
  RegisterMediaPayload,
} from './types'

export const mediaApi = {
  async getSignature(
    context: 'Post' | 'Message' | 'Avatar' | 'Cover' | 'Album' | 'Locket',
    resourceType: MediaResourceType = 'Image',
  ): Promise<MediaSignature> {
    const { data } = await http.post<MediaSignature>('/api/media/signature', {
      context,
      resourceType,
    })
    return data
  },

  /** Tải tệp lên nơi lưu trữ (Cloudinary hoặc Local) và trả về metadata để đăng ký. */
  async upload(
    signature: MediaSignature,
    file: File,
    options?: { isEncrypted?: boolean; resourceType?: MediaResourceType },
  ): Promise<LocalUploadResult> {
    const isEncrypted = Boolean(options?.isEncrypted)
    const resolvedMime = isEncrypted ? 'application/octet-stream' : resolveFileMimeType(file)
    const detectedKind =
      options?.resourceType ?? (isEncrypted ? 'File' : (detectMediaKind(resolvedMime) ?? 'Image'))

    if (signature.provider === 'Cloudinary') {
      const form = new FormData()
      form.append('file', file)
      form.append('api_key', signature.apiKey)
      form.append('timestamp', String(signature.timestamp))
      form.append('signature', signature.signature)
      form.append('folder', signature.folder)
      if (signature.uploadPreset) {
        form.append('upload_preset', signature.uploadPreset)
      }

      // Dùng axios trực tiếp để KHÔNG gửi access token của Comink tới Cloudinary.
      const { data } = await axios.post<{
        public_id: string
        secure_url: string
        bytes: number
        width?: number
        height?: number
        duration?: number
      }>(signature.uploadUrl, form)

      const thumbnailUrl =
        !isEncrypted && detectedKind === 'Image'
          ? data.secure_url
          : !isEncrypted && detectedKind === 'Video'
            ? deriveCloudinaryVideoThumbnail(data.secure_url)
            : null

      return {
        provider: 'Cloudinary',
        providerPublicId: data.public_id,
        url: data.secure_url,
        mimeType: resolvedMime || 'application/octet-stream',
        sizeBytes: data.bytes || file.size,
        thumbnailUrl,
        originalFilename: isEncrypted ? 'encrypted.cenc' : file.name,
        resourceType: detectedKind,
        width: isEncrypted ? null : (data.width ?? null),
        height: isEncrypted ? null : (data.height ?? null),
        durationSeconds:
          !isEncrypted && typeof data.duration === 'number'
            ? Number(data.duration.toFixed(2))
            : null,
      }
    }

    const form = new FormData()
    form.append('file', file)
    const { data } = await http.post<LocalUploadResult>(signature.uploadUrl, form, {
      headers: { 'Content-Type': 'multipart/form-data' },
    })

    return {
      ...data,
      originalFilename: isEncrypted ? 'encrypted.cenc' : (data.originalFilename ?? file.name),
      resourceType: options?.resourceType ?? data.resourceType ?? detectedKind,
      thumbnailUrl: isEncrypted
        ? null
        : (data.thumbnailUrl ?? (detectedKind === 'Image' ? data.url : null)),
    }
  },

  async register(payload: RegisterMediaPayload): Promise<MediaAsset> {
    const { data } = await http.post<MediaAsset>('/api/media', payload)
    return data
  },

  async listMine(
    options: {
      type?: 'All' | MediaResourceType
      context?: string
      search?: string
      cursor?: string | null
      limit?: number
    } = {},
  ): Promise<PagedResult<MyMediaItem>> {
    const params: Record<string, string | number> = { limit: options.limit ?? 24 }
    if (options.type && options.type !== 'All') params.type = options.type
    if (options.context && options.context !== 'All') params.context = options.context
    if (options.search?.trim()) params.search = options.search.trim()
    if (options.cursor) params.cursor = options.cursor

    const { data } = await http.get<PagedResult<MyMediaItem>>('/api/media/me', { params })
    return data
  },

  async getUsage(): Promise<MediaUsage> {
    const { data } = await http.get<MediaUsage>('/api/media/me/usage')
    return data
  },

  async remove(id: string): Promise<void> {
    await http.delete(`/api/media/${id}`)
  },
}
