import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../../media/domain/media_models.dart';

/// Danh sách album của một người dùng (`GET /api/users/{userId}/albums`).
final userAlbumsProvider =
    FutureProvider.autoDispose.family<List<AlbumSummary>, String>((ref, userId) async {
  final data = await ref.watch(apiClientProvider).get('/api/users/$userId/albums');
  if (data is! List) {
    throw const ApiException(code: 'INTERNAL_ERROR');
  }
  return data
      .whereType<Map>()
      .map((item) => AlbumSummary.fromJson(item.cast<String, dynamic>()))
      .toList(growable: false);
});

/// Chi tiết một album kèm danh sách ảnh/video (`GET /api/albums/{albumId}`).
final albumDetailProvider =
    FutureProvider.autoDispose.family<AlbumDetail, String>((ref, albumId) async {
  final data = await ref.watch(apiClientProvider).get('/api/albums/$albumId');
  if (data is! Map) {
    throw const ApiException(code: 'INTERNAL_ERROR');
  }
  return AlbumDetail.fromJson(data.cast<String, dynamic>());
});
