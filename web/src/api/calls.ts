/** Gọi API cuộc gọi — `/api/calls` (docs/05_api_contract.md mục 9). */
import { http } from '../lib/http'
import type { PagedResult } from './types'

export type CallType = 'Audio' | 'Video'

export interface CallParticipant {
  userId: string
  displayName: string
  status: string
  invitedAt: string
}

export interface CallRecordingDto {
  id: string
  callId: string
  startedBy: string
  startedByDisplayName: string
  status: 'Recording' | 'Processing' | 'Completed' | 'Failed' | string
  fileUrl: string | null
  format: string
  durationSeconds: number | null
  sizeBytes: number | null
  startedAt: string
  endedAt: string | null
  errorMessage: string | null
}

export interface CallDto {
  id: string
  conversationId: string
  type: CallType
  status: string
  roomName: string
  initiatedBy: string
  createdAt: string
  answeredAt: string | null
  endedAt: string | null
  durationSeconds: number | null
  endReason: string | null
  participants: CallParticipant[]
  activeRecording?: CallRecordingDto | null
  recordingCount?: number
}

export interface CallToken {
  url: string
  token: string
  roomName: string
  expiresAt: string
}

export type CallConversationType = 'Direct' | 'Group'

/** Người còn lại trong hội thoại 1–1 (lịch sử cuộc gọi). */
export interface CallPeer {
  userId: string
  displayName: string
  avatarUrl: string | null
}

export interface CallSummary {
  id: string
  conversationId: string
  type: CallType
  status: string
  endReason: string | null
  createdAt: string
  durationSeconds: number | null
  initiatedBy: string
  iWasInitiator: boolean
  myStatus: string
  isMissed: boolean
  conversationType: CallConversationType
  conversationTitle: string | null
  peer: CallPeer | null
  initiatorDisplayName: string
  answeredAt: string | null
  endedAt: string | null
  recordingCount?: number
}

export interface StartCallPayload {
  conversationId?: string
  participantIds?: string[]
  type: CallType
}

export const callsApi = {
  /** Bắt đầu cuộc gọi 1–1 (trong hội thoại) hoặc nhóm (participantIds). */
  async start(payload: StartCallPayload): Promise<CallDto> {
    const { data } = await http.post<CallDto>('/api/calls', payload)
    return data
  },

  async get(callId: string): Promise<CallDto> {
    const { data } = await http.get<CallDto>(`/api/calls/${callId}`)
    return data
  },

  /** Token LiveKit ngắn hạn (10 phút) — gọi lại nếu cuộc gọi kéo dài. */
  async token(callId: string): Promise<CallToken> {
    const { data } = await http.post<CallToken>(`/api/calls/${callId}/token`)
    return data
  },

  async answer(callId: string): Promise<CallDto> {
    const { data } = await http.post<CallDto>(`/api/calls/${callId}/answer`)
    return data
  },

  async decline(callId: string): Promise<CallDto> {
    const { data } = await http.post<CallDto>(`/api/calls/${callId}/decline`)
    return data
  },

  async end(callId: string): Promise<CallDto> {
    const { data } = await http.post<CallDto>(`/api/calls/${callId}/end`)
    return data
  },

  async history(
    cursor?: string | null,
    filter: 'all' | 'missed' = 'all',
  ): Promise<PagedResult<CallSummary>> {
    const { data } = await http.get<PagedResult<CallSummary>>('/api/calls', {
      params: { filter, ...(cursor ? { cursor } : {}) },
    })
    return data
  },

  async startRecording(callId: string): Promise<CallRecordingDto> {
    const { data } = await http.post<CallRecordingDto>(`/api/calls/${callId}/recording/start`)
    return data
  },

  async stopRecording(callId: string): Promise<CallRecordingDto> {
    const { data } = await http.post<CallRecordingDto>(`/api/calls/${callId}/recording/stop`)
    return data
  },

  async recordings(callId: string): Promise<CallRecordingDto[]> {
    const { data } = await http.get<CallRecordingDto[]>(`/api/calls/${callId}/recordings`)
    return data
  },
}
