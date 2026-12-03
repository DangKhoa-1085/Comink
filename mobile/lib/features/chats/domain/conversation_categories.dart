import 'package:flutter/material.dart';

/// Siêu dữ liệu hiển thị cho 5 thẻ màu phân loại hội thoại (khớp `ConversationRules.AllowedCategories` ở backend).
class ConversationCategoryMeta {
  const ConversationCategoryMeta({
    required this.id,
    required this.labelKey,
    required this.color,
  });

  final String id;
  final String labelKey;
  final Color color;
}

const List<ConversationCategoryMeta> conversationCategories = [
  ConversationCategoryMeta(
    id: 'CloseFriends',
    labelKey: 'chat_cat_close_friends',
    color: Color(0xFFF43F5E),
  ),
  ConversationCategoryMeta(
    id: 'Work',
    labelKey: 'chat_cat_work',
    color: Color(0xFF0EA5E9),
  ),
  ConversationCategoryMeta(
    id: 'Family',
    labelKey: 'chat_cat_family',
    color: Color(0xFF10B981),
  ),
  ConversationCategoryMeta(
    id: 'Study',
    labelKey: 'chat_cat_study',
    color: Color(0xFF8B5CF6),
  ),
  ConversationCategoryMeta(
    id: 'Important',
    labelKey: 'chat_cat_important',
    color: Color(0xFFF59E0B),
  ),
];

ConversationCategoryMeta? getCategoryMeta(String? id) {
  if (id == null || id.isEmpty) {
    return null;
  }
  for (final item in conversationCategories) {
    if (item.id == id) {
      return item;
    }
  }
  return null;
}
