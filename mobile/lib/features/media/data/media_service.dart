import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../../../core/network/api_client.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../domain/media_models.dart';

/// Tải ảnh, video hoặc tệp đính kèm lên Cloudinary (nếu có khoá) hoặc backend local (dev), rồi đăng ký media.
class MediaService {
  MediaService(this._api);

  static const int maxImageBytes = 5 * 1024 * 1024;
  static const int maxVideoBytes = 250 * 1024 * 1024;
  static const int maxFileBytes = 100 * 1024 * 1024;
  static const int maxImagesPerPost = 10;

  static const Map<String, String> _extensionMimeMap = {
    'jpg': 'image/jpeg',
    'jpeg': 'image/jpeg',
    'png': 'image/png',
    'webp': 'image/webp',
    'gif': 'image/gif',
    'mp4': 'video/mp4',
    'webm': 'video/webm',
    'mov': 'video/quicktime',
    'pdf': 'application/pdf',
    'doc': 'application/msword',
    'docx': 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
    'xls': 'application/vnd.ms-excel',
    'xlsx': 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',
    'ppt': 'application/vnd.ms-powerpoint',
    'pptx': 'application/vnd.openxmlformats-officedocument.presentationml.presentation',
    'txt': 'text/plain',
    'zip': 'application/zip',
  };

  final ApiClient _api;
  final Dio _uploadDio = Dio();

  /// Xác định MIME type từ tên tệp (khớp danh sách cho phép của backend).
  static String? mimeTypeForFileName(String fileName) {
    final dot = fileName.lastIndexOf('.');
    if (dot < 0 || dot == fileName.length - 1) {
      return null;
    }
    final ext = fileName.substring(dot + 1).toLowerCase();
    return _extensionMimeMap[ext];
  }

  /// Phân loại resourceType (`Image` / `Video` / `File`) từ MIME type.
  static String? detectResourceType(String mimeType) {
    final lower = mimeType.toLowerCase();
    if (lower.startsWith('image/')) {
      return 'Image';
    }
    if (lower.startsWith('video/')) {
      return 'Video';
    }
    if (_extensionMimeMap.containsValue(lower)) {
      return 'File';
    }
    return null;
  }

  static int maxBytesForResourceType(String resourceType) => switch (resourceType) {
        'Video' => maxVideoBytes,
        'File' => maxFileBytes,
        _ => maxImageBytes,
      };

  /// Sinh URL ảnh thu nhỏ từ video Cloudinary (lấy khung hình đầu `.jpg`).
  static String? deriveCloudinaryVideoThumbnail(String url) {
    if (!url.contains('/video/upload/')) {
      return null;
    }
    final transformed = url.replaceFirst('/video/upload/', '/video/upload/so_0,f_jpg/');
    return transformed.replaceFirstMapped(
      RegExp(r'\.(mp4|webm|mov)(\?.*)?$', caseSensitive: false),
      (match) => '.jpg${match.group(2) ?? ''}',
    );
  }

  /// Định dạng dung lượng tệp gọn dễ đọc (B, KB, MB, GB).
  static String formatFileSize(int bytes) {
    if (bytes <= 0) {
      return '0 B';
    }
    if (bytes < 1024) {
      return '$bytes B';
    }
    if (bytes < 1024 * 1024) {
      return '${(bytes / 1024).toStringAsFixed(1)} KB';
    }
    if (bytes < 1024 * 1024 * 1024) {
      return '${(bytes / (1024 * 1024)).toStringAsFixed(1)} MB';
    }
    return '${(bytes / (1024 * 1024 * 1024)).toStringAsFixed(2)} GB';
  }

  /// Tải nhiều tệp (`XFile`) và trả về danh sách `mediaIds` theo đúng thứ tự.
  Future<List<String>> uploadAll(
    List<XFile> files, {
    required String context,
  }) async {
    final ids = <String>[];
    for (final file in files) {
      final asset = await upload(file, context: context);
      ids.add(asset.id);
    }
    return ids;
  }

  Future<MediaAsset> upload(XFile file, {required String context}) async {
    if (file.path.isNotEmpty) {
      return uploadPath(
        path: file.path,
        fileName: file.name,
        context: context,
      );
    }

    final mimeType = mimeTypeForFileName(file.name);
    if (mimeType == null) {
      throw const ApiException(code: 'MEDIA_UNSUPPORTED_TYPE');
    }
    final bytes = await file.readAsBytes();
    return uploadBytes(
      bytes,
      fileName: file.name,
      mimeType: mimeType,
      context: context,
    );
  }

  /// Tải tệp từ đường dẫn đĩa (tối ưu cho video/tài liệu lớn mà không nạp toàn bộ vào RAM).
  Future<MediaAsset> uploadPath({
    required String path,
    required String fileName,
    required String context,
    int? sizeBytes,
  }) async {
    final mimeType = mimeTypeForFileName(fileName);
    if (mimeType == null) {
      throw const ApiException(code: 'MEDIA_UNSUPPORTED_TYPE');
    }
    final resourceType = detectResourceType(mimeType);
    if (resourceType == null) {
      throw const ApiException(code: 'MEDIA_UNSUPPORTED_TYPE');
    }

    final resolvedSize = sizeBytes ?? await File(path).length();
    final maxBytes = maxBytesForResourceType(resourceType);
    if (resolvedSize <= 0 || resolvedSize > maxBytes) {
      throw const ApiException(code: 'MEDIA_TOO_LARGE');
    }

    final signature = await _requestSignature(context, resourceType);
    final multipart = await MultipartFile.fromFile(path, filename: fileName);
    final uploaded = await _performUpload(
      signature: signature,
      multipartFile: multipart,
      mimeType: mimeType,
      resourceType: resourceType,
      fileName: fileName,
      fallbackSizeBytes: resolvedSize,
    );

    return _registerUploadedAsset(
      uploaded: uploaded,
      context: context,
      fallbackMimeType: mimeType,
      fallbackFileName: fileName,
    );
  }

  /// Tải dữ liệu dạng byte (ví dụ ảnh Locket đã cắt/lọc màu) rồi đăng ký asset.
  Future<MediaAsset> uploadBytes(
    Uint8List bytes, {
    required String fileName,
    required String mimeType,
    required String context,
  }) async {
    final resourceType = detectResourceType(mimeType);
    if (resourceType == null) {
      throw const ApiException(code: 'MEDIA_UNSUPPORTED_TYPE');
    }
    final maxBytes = maxBytesForResourceType(resourceType);
    if (bytes.isEmpty || bytes.length > maxBytes) {
      throw const ApiException(code: 'MEDIA_TOO_LARGE');
    }

    final signature = await _requestSignature(context, resourceType);
    final multipart = MultipartFile.fromBytes(bytes, filename: fileName);
    final uploaded = await _performUpload(
      signature: signature,
      multipartFile: multipart,
      mimeType: mimeType,
      resourceType: resourceType,
      fileName: fileName,
      fallbackSizeBytes: bytes.length,
    );

    return _registerUploadedAsset(
      uploaded: uploaded,
      context: context,
      fallbackMimeType: mimeType,
      fallbackFileName: fileName,
    );
  }

  /// Tải tệp `.cenc` đã mã hóa đầu cuối (tối đa 50 MB) và đăng ký asset kèm `isEncrypted: true`.
  Future<MediaAsset> uploadEncryptedBytes(
    Uint8List encryptedBytes, {
    required String logicalResourceType,
    required String originalFileName,
    required String originalMimeType,
    int? width,
    int? height,
    double? durationSeconds,
  }) async {
    const maxEncryptedBytes = 50 * 1024 * 1024;
    if (encryptedBytes.isEmpty || encryptedBytes.length > maxEncryptedBytes) {
      throw const ApiException(code: 'MEDIA_TOO_LARGE');
    }

    // Luôn xin chữ ký File (raw) trên Cloudinary vì dữ liệu `.cenc` là nhị phân mã hóa.
    final signature = await _requestSignature('Message', 'File');
    final multipart = MultipartFile.fromBytes(encryptedBytes, filename: 'encrypted.cenc');
    final uploaded = await _performUpload(
      signature: signature,
      multipartFile: multipart,
      mimeType: 'application/octet-stream',
      resourceType: 'File',
      fileName: 'encrypted.cenc',
      fallbackSizeBytes: encryptedBytes.length,
    );

    return _registerUploadedAsset(
      uploaded: LocalUploadResult(
        provider: uploaded.provider,
        providerPublicId: uploaded.providerPublicId,
        url: uploaded.url,
        mimeType: 'application/octet-stream',
        sizeBytes: encryptedBytes.length,
        resourceType: logicalResourceType,
        thumbnailUrl: null,
        originalFilename: 'encrypted.cenc',
        width: width,
        height: height,
        durationSeconds: durationSeconds,
      ),
      context: 'Message',
      fallbackMimeType: 'application/octet-stream',
      fallbackFileName: 'encrypted.cenc',
      isEncrypted: true,
      resourceTypeOverride: logicalResourceType,
    );
  }

  Future<MediaSignature> _requestSignature(String context, String resourceType) async {
    final signatureData = await _api.post(
      '/api/media/signature',
      data: {'context': context, 'resourceType': resourceType},
    );
    if (signatureData is! Map) {
      throw const ApiException(code: 'INTERNAL_ERROR');
    }
    return MediaSignature.fromJson(signatureData.cast<String, dynamic>());
  }

  Future<LocalUploadResult> _performUpload({
    required MediaSignature signature,
    required MultipartFile multipartFile,
    required String mimeType,
    required String resourceType,
    required String fileName,
    required int fallbackSizeBytes,
  }) async {
    if (signature.isCloudinary) {
      return _uploadToCloudinary(
        signature: signature,
        multipartFile: multipartFile,
        mimeType: mimeType,
        resourceType: resourceType,
        fileName: fileName,
        fallbackSizeBytes: fallbackSizeBytes,
      );
    }

    final form = FormData.fromMap({'file': multipartFile});
    final data = await _api.postMultipart(signature.uploadUrl, form);
    if (data is! Map) {
      throw const ApiException(code: 'INTERNAL_ERROR');
    }
    return LocalUploadResult.fromJson(data.cast<String, dynamic>());
  }

  Future<LocalUploadResult> _uploadToCloudinary({
    required MediaSignature signature,
    required MultipartFile multipartFile,
    required String mimeType,
    required String resourceType,
    required String fileName,
    required int fallbackSizeBytes,
  }) async {
    final form = FormData.fromMap({
      'file': multipartFile,
      'api_key': signature.apiKey,
      'timestamp': signature.timestamp,
      'signature': signature.signature,
      'folder': signature.folder,
      if (signature.uploadPreset.isNotEmpty) 'upload_preset': signature.uploadPreset,
    });

    try {
      final response = await _uploadDio.post<dynamic>(signature.uploadUrl, data: form);
      final data = response.data;
      if (data is! Map) {
        throw const ApiException(code: 'MEDIA_UPLOAD_FAILED');
      }
      final json = data.cast<String, dynamic>();
      final secureUrl = (json['secure_url'] ?? '').toString();
      final thumb = resourceType == 'Image'
          ? secureUrl
          : resourceType == 'Video'
              ? deriveCloudinaryVideoThumbnail(secureUrl)
              : null;

      return LocalUploadResult(
        provider: 'Cloudinary',
        providerPublicId: (json['public_id'] ?? '').toString(),
        url: secureUrl,
        mimeType: mimeType,
        sizeBytes: json['bytes'] is int
            ? json['bytes'] as int
            : int.tryParse(json['bytes']?.toString() ?? '') ?? fallbackSizeBytes,
        resourceType: resourceType,
        thumbnailUrl: thumb,
        originalFilename: fileName,
        width: json['width'] is int ? json['width'] as int : null,
        height: json['height'] is int ? json['height'] as int : null,
        durationSeconds: json['duration'] is num ? (json['duration'] as num).toDouble() : null,
      );
    } on DioException {
      throw const ApiException(code: 'MEDIA_UPLOAD_FAILED');
    }
  }

  Future<MediaAsset> _registerUploadedAsset({
    required LocalUploadResult uploaded,
    required String context,
    required String fallbackMimeType,
    required String fallbackFileName,
    bool isEncrypted = false,
    String? resourceTypeOverride,
  }) async {
    final registerData = await _api.post(
      '/api/media',
      data: {
        'providerPublicId': uploaded.providerPublicId,
        'url': uploaded.url,
        'thumbnailUrl': isEncrypted ? null : uploaded.thumbnailUrl,
        'mimeType': uploaded.mimeType.isEmpty ? fallbackMimeType : uploaded.mimeType,
        'sizeBytes': uploaded.sizeBytes,
        'width': uploaded.width,
        'height': uploaded.height,
        'context': context,
        'originalFilename': uploaded.originalFilename ?? fallbackFileName,
        'durationSeconds': uploaded.durationSeconds,
        if (isEncrypted) 'isEncrypted': true,
        'resourceType': ?resourceTypeOverride,
      },
    );
    if (registerData is! Map) {
      throw const ApiException(code: 'INTERNAL_ERROR');
    }
    return MediaAsset.fromJson(registerData.cast<String, dynamic>());
  }
}

final mediaServiceProvider = Provider<MediaService>((ref) {
  return MediaService(ref.watch(apiClientProvider));
});
