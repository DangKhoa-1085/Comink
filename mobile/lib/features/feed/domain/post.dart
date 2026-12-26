import '../../friends/domain/friends_models.dart';

/// Tổng số lượt theo từng loại cảm xúc của bài viết.
class PostReactionCount {
  const PostReactionCount({required this.type, required this.count});

  final String type;
  final int count;

  factory PostReactionCount.fromJson(Map<String, dynamic> json) => PostReactionCount(
        type: (json['type'] ?? 'Like').toString(),
        count: Post._intValue(json['count']),
      );
}

/// Một người dùng đã thả cảm xúc trên bài viết kèm trạng thái quan hệ.
class PostReactionItem {
  const PostReactionItem({
    required this.user,
    required this.reactionType,
    required this.createdAt,
  });

  final UserSummary user;
  final String reactionType;
  final DateTime createdAt;

  factory PostReactionItem.fromJson(Map<String, dynamic> json) => PostReactionItem(
        user: UserSummary.fromJson(
          (json['user'] as Map?)?.cast<String, dynamic>() ?? const {},
        ),
        reactionType: (json['reactionType'] ?? 'Like').toString(),
        createdAt:
            DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
                DateTime.now(),
      );
}

/// Phản hồi danh sách người thả cảm xúc bài viết (có phân trang con trỏ).
class PostReactionsPage {
  const PostReactionsPage({
    required this.totalCount,
    required this.counts,
    required this.items,
    required this.nextCursor,
    required this.hasMore,
  });

  final int totalCount;
  final List<PostReactionCount> counts;
  final List<PostReactionItem> items;
  final String? nextCursor;
  final bool hasMore;

  factory PostReactionsPage.fromJson(Map<String, dynamic> json) => PostReactionsPage(
        totalCount: Post._intValue(json['totalCount']),
        counts: (json['counts'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => PostReactionCount.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
        items: (json['items'] as List<dynamic>? ?? const [])
            .whereType<Map>()
            .map((item) => PostReactionItem.fromJson(item.cast<String, dynamic>()))
            .toList(growable: false),
        nextCursor: json['nextCursor']?.toString(),
        hasMore: json['hasMore'] == true,
      );
}

/// Người dùng rút gọn trong bài viết/bình luận.
class PostAuthor {
  const PostAuthor({
    required this.id,
    required this.userName,
    required this.displayName,
    this.avatarUrl,
    this.bio,
  });

  final String id;
  final String userName;
  final String displayName;
  final String? avatarUrl;
  final String? bio;

  factory PostAuthor.fromJson(Map<String, dynamic> json) => PostAuthor(
        id: (json['id'] ?? '').toString(),
        userName: (json['userName'] ?? '').toString(),
        displayName: (json['displayName'] ?? '').toString(),
        avatarUrl: _nullable(json['avatarUrl']),
        bio: _nullable(json['bio']),
      );

  static String? _nullable(dynamic value) {
    final text = value?.toString().trim();
    return (text == null || text.isEmpty) ? null : text;
  }
}

class PostMediaItem {
  const PostMediaItem({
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

  factory PostMediaItem.fromJson(Map<String, dynamic> json) => PostMediaItem(
        id: (json['id'] ?? '').toString(),
        url: (json['url'] ?? '').toString(),
        thumbnailUrl: PostAuthor._nullable(json['thumbnailUrl']),
        width: json['width'] is int ? json['width'] as int : null,
        height: json['height'] is int ? json['height'] as int : null,
        resourceType: (json['resourceType'] ?? 'Image').toString(),
        mimeType: PostAuthor._nullable(json['mimeType']),
        originalFilename: PostAuthor._nullable(json['originalFilename']),
        sizeBytes: json['sizeBytes'] is int
            ? json['sizeBytes'] as int
            : int.tryParse(json['sizeBytes']?.toString() ?? '') ?? 0,
        durationSeconds: json['durationSeconds'] is num
            ? (json['durationSeconds'] as num).toDouble()
            : double.tryParse(json['durationSeconds']?.toString() ?? ''),
      );
}

/// Bài viết trên bảng tin.
class Post {
  const Post({
    required this.id,
    required this.author,
    required this.visibility,
    required this.media,
    required this.likeCount,
    required this.commentCount,
    required this.shareCount,
    required this.likedByMe,
    required this.isMine,
    required this.createdAt,
    this.myReaction,
    this.reactionSummary = const [],
    this.content,
    this.sharedPost,
  });

  final String id;
  final PostAuthor author;
  final String? content;
  final String visibility;
  final List<PostMediaItem> media;
  final Post? sharedPost;
  final int likeCount;
  final int commentCount;
  final int shareCount;
  final bool likedByMe;
  final String? myReaction;
  final List<PostReactionCount> reactionSummary;
  final bool isMine;
  final DateTime createdAt;

  /// Cảm xúc hiện tại của người xem; tương thích ngược khi backend cũ chỉ trả `likedByMe`.
  String? get activeReaction {
    final normalized = myReaction?.trim();
    if (normalized != null && normalized.isNotEmpty) {
      return normalized;
    }
    return likedByMe ? 'Like' : null;
  }

  factory Post.fromJson(Map<String, dynamic> json) {
    final mediaJson = json['media'] as List<dynamic>? ?? const [];
    final summaryJson = json['reactionSummary'] as List<dynamic>? ?? const [];
    final shared = json['sharedPost'];
    return Post(
      id: (json['id'] ?? '').toString(),
      author: PostAuthor.fromJson((json['author'] as Map?)?.cast<String, dynamic>() ?? const {}),
      content: (json['content']?.toString().trim().isEmpty ?? true) ? null : json['content'].toString(),
      visibility: (json['visibility'] ?? 'Friends').toString(),
      media: mediaJson
          .whereType<Map>()
          .map((item) => PostMediaItem.fromJson(item.cast<String, dynamic>()))
          .toList(growable: false),
      sharedPost: shared is Map ? Post.fromJson(shared.cast<String, dynamic>()) : null,
      likeCount: _intValue(json['likeCount']),
      commentCount: _intValue(json['commentCount']),
      shareCount: _intValue(json['shareCount']),
      likedByMe: json['likedByMe'] == true,
      myReaction: PostAuthor._nullable(json['myReaction']),
      reactionSummary: summaryJson
          .whereType<Map>()
          .map((item) => PostReactionCount.fromJson(item.cast<String, dynamic>()))
          .toList(growable: false),
      isMine: json['isMine'] == true,
      createdAt: DateTime.tryParse((json['createdAt'] ?? '').toString())?.toLocal() ??
          DateTime.now(),
    );
  }

  static int _intValue(dynamic value) =>
      value is int ? value : int.tryParse(value?.toString() ?? '') ?? 0;
}

/// Một trang bảng tin: bài mới nhất trước + con trỏ trang cũ hơn.
class FeedHistory {
  const FeedHistory({
    required this.posts,
    required this.nextCursor,
    required this.hasMore,
  });

  final List<Post> posts;
  final String? nextCursor;
  final bool hasMore;
}

