String? _cleanMediaStr(Object? value) {
  final text = value?.toString().trim();
  return (text == null || text.isEmpty) ? null : text;
}

int _intMediaVal(Object? value) =>
    value is int ? value : int.tryParse(value?.toString() ?? '') ?? 0;

int? _nullableIntVal(Object? value) {
  if (value == null) {
    return null;
  }
  return value is int ? value : int.tryParse(value.toString());
}

double? _nullableDoubleVal(Object? value) {
  if (value == null) {
    return null;
  }
  if (value is num) {
    return value.toDouble();
  }
  return double.tryParse(value.toString());
}

DateTime _parseMediaDate(Object? value) =>
    DateTime.tryParse(value?.toString() ?? '')?.toLocal() ?? DateTime.now();

/// Thông tin backend cấp để tải tệp lên Cloudinary hoặc local.
class MediaSignature {
  const MediaSignature({
    required this.provider,
    required this.uploadUrl,
    required this.signature,
    required this.apiKey,
    required this.cloudName,
    required this.timestamp,
    required this.uploadPreset,
    required this.folder,
  });

  final String provider;
  final String uploadUrl;
  final String signature;
  final String apiKey;
  final String cloudName;
  final int timestamp;
  final String uploadPreset;
  final String folder;

  bool get isCloudinary => provider == 'Cloudinary';

  factory MediaSignature.fromJson(Map<String, dynamic> json) => MediaSignature(
        provider: (json['provider'] ?? 'Local').toString(),
        uploadUrl: (json['uploadUrl'] ?? '').toString(),
        signature: (json['signature'] ?? '').toString(),
        apiKey: (json['apiKey'] ?? '').toString(),
        cloudName: (json['cloudName'] ?? '').toString(),
        timestamp: _intMediaVal(json['timestamp']),
        uploadPreset: (json['uploadPreset'] ?? '').toString(),
        folder: (json['folder'] ?? '').toString(),
      );
}

class LocalUploadResult {
  const LocalUploadResult({
    required this.provider,
    required this.providerPublicId,
    required this.url,
    required this.mimeType,
    required this.sizeBytes,
    this.resourceType = 'Image',
    this.thumbnailUrl,
    this.originalFilename,
    this.width,
    this.height,
    this.durationSeconds,
  });

  final String provider;
  final String providerPublicId;
  final String url;
  final String mimeType;
  final int sizeBytes;
  final String resourceType;
  final String? thumbnailUrl;
  final String? originalFilename;
  final int? width;
  final int? height;
  final double? durationSeconds;

  factory LocalUploadResult.fromJson(Map<String, dynamic> json) => LocalUploadResult(
        provider: (json['provider'] ?? '').toString(),
        providerPublicId: (json['providerPublicId'] ?? '').toString(),
        url: (json['url'] ?? '').toString(),
        mimeType: (json['mimeType'] ?? '').toString(),
        sizeBytes: _intMediaVal(json['sizeBytes']),
        resourceType: (json['resourceType'] ?? 'Image').toString(),
        thumbnailUrl: _cleanMediaStr(json['thumbnailUrl']),
        originalFilename: _cleanMediaStr(json['originalFilename']),
        width: _nullableIntVal(json['width']),
        height: _nullableIntVal(json['height']),
        durationSeconds: _nullableDoubleVal(json['durationSeconds']),
      );
}

/// Tài sản media đã đăng ký trong DB, dùng làm `mediaIds` khi đăng bài/gửi tin.
class MediaAsset {
  const MediaAsset({
    required this.id,
    required this.url,
    this.thumbnailUrl,
    this.width,
    this.height,
    this.resourceType = 'Image',
    this.mimeType,
    this.originalFilename,
    this.sizeBytes = 0,
    this.durationSeconds,
  });

  final String id;
  final String url;
  final String? thumbnailUrl;
  final int? width;
  final int? height;
  final String resourceType;
  final String? mimeType;
  final String? originalFilename;
  final int sizeBytes;
  final double? durationSeconds;

  bool get isVideo => resourceType == 'Video';
  bool get isFile => resourceType == 'File';
  bool get isImage => !isVideo && !isFile;

  factory MediaAsset.fromJson(Map<String, dynamic> json) => MediaAsset(
        id: (json['id'] ?? '').toString(),
        url: (json['url'] ?? '').toString(),
        thumbnailUrl: _cleanMediaStr(json['thumbnailUrl']),
        width: _nullableIntVal(json['width']),
        height: _nullableIntVal(json['height']),
        resourceType: (json['resourceType'] ?? 'Image').toString(),
        mimeType: _cleanMediaStr(json['mimeType']),
        originalFilename: _cleanMediaStr(json['originalFilename']),
        sizeBytes: _intMediaVal(json['sizeBytes']),
        durationSeconds: _nullableDoubleVal(json['durationSeconds']),
      );
}

/// Một mục trong kho tệp cá nhân (`GET /api/media/me`).
class MyMediaItem {
  const MyMediaItem({
    required this.id,
    required this.url,
    required this.resourceType,
    required this.mimeType,
    required this.sizeBytes,
    required this.context,
    required this.createdAt,
    this.thumbnailUrl,
    this.originalFilename,
    this.width,
    this.height,
    this.durationSeconds,
  });

  final String id;
  final String url;
  final String? thumbnailUrl;
  final String resourceType;
  final String mimeType;
  final String? originalFilename;
  final int sizeBytes;
  final int? width;
  final int? height;
  final double? durationSeconds;
  final String context;
  final DateTime createdAt;

  bool get isVideo => resourceType == 'Video';
  bool get isFile => resourceType == 'File';
  bool get isImage => !isVideo && !isFile;

  factory MyMediaItem.fromJson(Map<String, dynamic> json) => MyMediaItem(
        id: (json['id'] ?? '').toString(),
        url: (json['url'] ?? '').toString(),
        thumbnailUrl: _cleanMediaStr(json['thumbnailUrl']),
        resourceType: (json['resourceType'] ?? 'Image').toString(),
        mimeType: (json['mimeType'] ?? '').toString(),
        originalFilename: _cleanMediaStr(json['originalFilename']),
        sizeBytes: _intMediaVal(json['sizeBytes']),
        width: _nullableIntVal(json['width']),
        height: _nullableIntVal(json['height']),
        durationSeconds: _nullableDoubleVal(json['durationSeconds']),
        context: (json['context'] ?? '').toString(),
        createdAt: _parseMediaDate(json['createdAt']),
      );
}

/// Thống kê dung lượng sử dụng (`GET /api/media/me/usage`).
class MediaUsage {
  const MediaUsage({
    required this.totalBytes,
    required this.maxBytes,
    required this.imageBytes,
    required this.videoBytes,
    required this.fileBytes,
    required this.totalCount,
  });

  final int totalBytes;
  final int maxBytes;
  final int imageBytes;
  final int videoBytes;
  final int fileBytes;
  final int totalCount;

  factory MediaUsage.fromJson(Map<String, dynamic> json) => MediaUsage(
        totalBytes: _intMediaVal(json['totalBytes']),
        maxBytes: _intMediaVal(json['maxBytes']),
        imageBytes: _intMediaVal(json['imageBytes']),
        videoBytes: _intMediaVal(json['videoBytes']),
        fileBytes: _intMediaVal(json['fileBytes']),
        totalCount: _intMediaVal(json['totalCount']),
      );
}

/// Tóm tắt một album ảnh/video.
class AlbumSummary {
  const AlbumSummary({
    required this.id,
    required this.ownerId,
    required this.title,
    required this.visibility,
    required this.itemCount,
    required this.isMine,
    required this.createdAt,
    required this.updatedAt,
    this.description,
    this.coverMediaId,
    this.coverUrl,
  });

  final String id;
  final String ownerId;
  final String title;
  final String? description;
  final String visibility;
  final String? coverMediaId;
  final String? coverUrl;
  final int itemCount;
  final bool isMine;
  final DateTime createdAt;
  final DateTime updatedAt;

  factory AlbumSummary.fromJson(Map<String, dynamic> json) => AlbumSummary(
        id: (json['id'] ?? '').toString(),
        ownerId: (json['ownerId'] ?? '').toString(),
        title: (json['title'] ?? '').toString(),
        description: _cleanMediaStr(json['description']),
        visibility: (json['visibility'] ?? 'Friends').toString(),
        coverMediaId: _cleanMediaStr(json['coverMediaId']),
        coverUrl: _cleanMediaStr(json['coverUrl']),
        itemCount: _intMediaVal(json['itemCount']),
        isMine: json['isMine'] == true,
        createdAt: _parseMediaDate(json['createdAt']),
        updatedAt: _parseMediaDate(json['updatedAt']),
      );
}

/// Một ảnh/video nằm trong album.
class AlbumItem {
  const AlbumItem({
    required this.mediaId,
    required this.url,
    required this.resourceType,
    required this.mimeType,
    required this.sizeBytes,
    required this.sortOrder,
    required this.addedAt,
    this.thumbnailUrl,
    this.originalFilename,
    this.width,
    this.height,
    this.durationSeconds,
  });

  final String mediaId;
  final String url;
  final String? thumbnailUrl;
  final String resourceType;
  final String mimeType;
  final String? originalFilename;
  final int sizeBytes;
  final int? width;
  final int? height;
  final double? durationSeconds;
  final int sortOrder;
  final DateTime addedAt;

  bool get isVideo => resourceType == 'Video';
  bool get isImage => !isVideo;

  factory AlbumItem.fromJson(Map<String, dynamic> json) => AlbumItem(
        mediaId: (json['mediaId'] ?? '').toString(),
        url: (json['url'] ?? '').toString(),
        thumbnailUrl: _cleanMediaStr(json['thumbnailUrl']),
        resourceType: (json['resourceType'] ?? 'Image').toString(),
        mimeType: (json['mimeType'] ?? '').toString(),
        originalFilename: _cleanMediaStr(json['originalFilename']),
        sizeBytes: _intMediaVal(json['sizeBytes']),
        width: _nullableIntVal(json['width']),
        height: _nullableIntVal(json['height']),
        durationSeconds: _nullableDoubleVal(json['durationSeconds']),
        sortOrder: _intMediaVal(json['sortOrder']),
        addedAt: _parseMediaDate(json['addedAt']),
      );
}

/// Chi tiết album kèm danh sách ảnh/video.
class AlbumDetail {
  const AlbumDetail({
    required this.id,
    required this.ownerId,
    required this.title,
    required this.visibility,
    required this.isMine,
    required this.createdAt,
    required this.updatedAt,
    required this.items,
    this.description,
    this.coverMediaId,
    this.coverUrl,
  });

  final String id;
  final String ownerId;
  final String title;
  final String? description;
  final String visibility;
  final String? coverMediaId;
  final String? coverUrl;
  final bool isMine;
  final DateTime createdAt;
  final DateTime updatedAt;
  final List<AlbumItem> items;

  factory AlbumDetail.fromJson(Map<String, dynamic> json) => AlbumDetail(
        id: (json['id'] ?? '').toString(),
        ownerId: (json['ownerId'] ?? '').toString(),
        title: (json['title'] ?? '').toString(),
        description: _cleanMediaStr(json['description']),
        visibility: (json['visibility'] ?? 'Friends').toString(),
        coverMediaId: _cleanMediaStr(json['coverMediaId']),
        coverUrl: _cleanMediaStr(json['coverUrl']),
        isMine: json['isMine'] == true,
        createdAt: _parseMediaDate(json['createdAt']),
        updatedAt: _parseMediaDate(json['updatedAt']),
        items: (json['items'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => AlbumItem.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
      );
}

/// Một tệp phương tiện/tài liệu đã gửi trong cuộc trò chuyện (`GET /api/conversations/{id}/media`).
class ConversationMediaItem {
  const ConversationMediaItem({
    required this.mediaId,
    required this.messageId,
    required this.senderId,
    required this.senderDisplayName,
    required this.url,
    required this.createdAt,
    this.thumbnailUrl,
    this.resourceType = 'Image',
    this.mimeType,
    this.originalFilename,
    this.sizeBytes = 0,
    this.width,
    this.height,
    this.durationSeconds,
    this.isEncrypted = false,
  });

  final String mediaId;
  final String messageId;
  final String senderId;
  final String senderDisplayName;
  final String url;
  final String? thumbnailUrl;
  final String resourceType;
  final String? mimeType;
  final String? originalFilename;
  final int sizeBytes;
  final int? width;
  final int? height;
  final double? durationSeconds;
  final DateTime createdAt;
  final bool isEncrypted;

  bool get isVideo => resourceType == 'Video';
  bool get isFile => resourceType == 'File';
  bool get isImage => !isVideo && !isFile;

  factory ConversationMediaItem.fromJson(Map<String, dynamic> json) =>
      ConversationMediaItem(
        mediaId: (json['mediaId'] ?? '').toString(),
        messageId: (json['messageId'] ?? '').toString(),
        senderId: (json['senderId'] ?? '').toString(),
        senderDisplayName: (json['senderDisplayName'] ?? '').toString(),
        url: (json['url'] ?? '').toString(),
        thumbnailUrl: _cleanMediaStr(json['thumbnailUrl']),
        resourceType: (json['resourceType'] ?? 'Image').toString(),
        mimeType: _cleanMediaStr(json['mimeType']),
        originalFilename: _cleanMediaStr(json['originalFilename']),
        sizeBytes: _intMediaVal(json['sizeBytes']),
        width: _nullableIntVal(json['width']),
        height: _nullableIntVal(json['height']),
        durationSeconds: _nullableDoubleVal(json['durationSeconds']),
        createdAt: _parseMediaDate(json['createdAt']),
        isEncrypted: json['isEncrypted'] == true,
      );
}
