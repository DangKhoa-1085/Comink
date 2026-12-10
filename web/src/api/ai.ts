/** Gọi API Trợ lý AI & Chatbox Google Gemini — `/api/ai`. */
import { http } from '../lib/http'
import type {
  AiConversationSummary,
  AiMessage,
  AiQuota,
  AiWritingTone,
  SendAiChatResponse,
  SummarizeConversationResponse,
  WritingAssistResponse,
} from './types'

export const aiApi = {
  async getQuota(): Promise<AiQuota> {
    const { data } = await http.get<AiQuota>('/api/ai/quota')
    return data
  },

  async listConversations(): Promise<AiConversationSummary[]> {
    const { data } = await http.get<AiConversationSummary[]>('/api/ai/conversations')
    return data
  },

  async getMessages(conversationId: string): Promise<AiMessage[]> {
    const { data } = await http.get<AiMessage[]>(`/api/ai/conversations/${conversationId}/messages`)
    return data
  },

  async deleteConversation(conversationId: string): Promise<void> {
    await http.delete(`/api/ai/conversations/${conversationId}`)
  },

  async sendChat(payload: {
    conversationId?: string | null
    message: string
    language?: string
    file?: File | null
  }): Promise<SendAiChatResponse> {
    if (payload.file) {
      const form = new FormData()
      form.append('file', payload.file)
      if (payload.conversationId) {
        form.append('conversationId', payload.conversationId)
      }
      if (payload.message) {
        form.append('message', payload.message)
      }
      if (payload.language) {
        form.append('language', payload.language)
      }

      const { data } = await http.post<SendAiChatResponse>('/api/ai/chat/with-file', form, {
        headers: { 'Content-Type': 'multipart/form-data' },
      })
      return data
    }

    const { data } = await http.post<SendAiChatResponse>('/api/ai/chat', {
      conversationId: payload.conversationId ?? null,
      message: payload.message,
      language: payload.language,
    })
    return data
  },

  async writingAssist(payload: {
    topic: string
    tone?: AiWritingTone
    language?: string
  }): Promise<WritingAssistResponse> {
    const { data } = await http.post<WritingAssistResponse>('/api/ai/writing-assist', payload)
    return data
  },

  async summarizeConversation(
    conversationId: string,
    payload?: { messageCount?: number; language?: string },
  ): Promise<SummarizeConversationResponse> {
    const { data } = await http.post<SummarizeConversationResponse>(
      `/api/ai/summarize/${conversationId}`,
      payload ?? {},
    )
    return data
  },
}
