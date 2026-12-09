import 'package:comink_mobile/features/chats/domain/chat_models.dart';
import 'package:comink_mobile/features/feed/domain/post.dart';
import 'package:comink_mobile/features/media/data/media_service.dart';
import 'package:comink_mobile/features/media/domain/media_models.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  group('MediaService helpers', () {
    test('mimeTypeForFileName and detectResourceType cover images, videos, files', () {
      expect(MediaService.mimeTypeForFileName('photo.jpg'), 'image/jpeg');
      expect(MediaService.mimeTypeForFileName('clip.MP4'), 'video/mp4');
      expect(MediaService.mimeTypeForFileName('report.pdf'), 'application/pdf');
      expect(MediaService.mimeTypeForFileName('slides.pptx'), isNotNull);
      expect(MediaService.mimeTypeForFileName('unknown.exe'), isNull);

      expect(MediaService.detectResourceType('image/png'), 'Image');
      expect(MediaService.detectResourceType('video/mp4'), 'Video');
      expect(MediaService.detectResourceType('application/pdf'), 'File');
      expect(MediaService.detectResourceType('application/x-msdownload'), isNull);
    });

    test('maxBytesForResourceType and formatFileSize return expected values', () {
      expect(MediaService.maxBytesForResourceType('Image'), 5 * 1024 * 1024);
      expect(MediaService.maxBytesForResourceType('Video'), 250 * 1024 * 1024);
      expect(MediaService.maxBytesForResourceType('File'), 100 * 1024 * 1024);

      expect(MediaService.formatFileSize(512), '512 B');
      expect(MediaService.formatFileSize(1536), '1.5 KB');
      expect(MediaService.formatFileSize(3 * 1024 * 1024), '3.0 MB');
    });

    test('deriveCloudinaryVideoThumbnail converts Cloudinary video URL to jpg frame', () {
      const videoUrl = 'https://res.cloudinary.com/demo/video/upload/v123/sample.mp4';
      expect(
        MediaService.deriveCloudinaryVideoThumbnail(videoUrl),
        'https://res.cloudinary.com/demo/video/upload/so_0,f_jpg/v123/sample.jpg',
      );
      expect(MediaService.deriveCloudinaryVideoThumbnail('https://example.com/a.mp4'), isNull);
    });
  });

  group('Media & Album models', () {
    test('AlbumSummary and AlbumDetail parse JSON payloads', () {
      final summary = AlbumSummary.fromJson({
        'id': 'a1',
        'ownerId': 'u1',
        'title': 'Kỷ niệm K22',
        'description': 'Ảnh tốt nghiệp',
        'visibility': 'Friends',
        'coverUrl': 'https://cdn.example.com/c.jpg',
        'itemCount': 5,
        'isMine': true,
        'createdAt': '2026-12-01T10:00:00Z',
        'updatedAt': '2026-12-01T10:00:00Z',
      });
      final detail = AlbumDetail.fromJson({
        'id': 'a1',
        'ownerId': 'u1',
        'title': 'Kỷ niệm K22',
        'visibility': 'Friends',
        'isMine': true,
        'createdAt': '2026-12-01T10:00:00Z',
        'updatedAt': '2026-12-01T10:00:00Z',
        'items': [
          {
            'mediaId': 'm1',
            'url': 'https://cdn.example.com/v.mp4',
            'resourceType': 'Video',
            'mimeType': 'video/mp4',
            'sizeBytes': 4096,
            'sortOrder': 0,
            'addedAt': '2026-12-01T10:00:00Z',
          },
        ],
      });

      expect(summary.title, 'Kỷ niệm K22');
      expect(summary.itemCount, 5);
      expect(summary.isMine, isTrue);
      expect(detail.items.single.isVideo, isTrue);
      expect(detail.items.single.mediaId, 'm1');
    });

    test('MyMediaItem, MediaUsage, ConversationMediaItem, PostMediaItem and MessageAttachment parse resource metadata',
        () {
      final myItem = MyMediaItem.fromJson({
        'id': 'mm1',
        'url': 'https://cdn.example.com/doc.pdf',
        'resourceType': 'File',
        'mimeType': 'application/pdf',
        'originalFilename': 'de-cuong.pdf',
        'sizeBytes': 2048,
        'context': 'Message',
        'createdAt': '2026-12-01T10:00:00Z',
      });
      final usage = MediaUsage.fromJson({
        'totalBytes': 10240,
        'maxBytes': 2147483648,
        'imageBytes': 4096,
        'videoBytes': 4096,
        'fileBytes': 2048,
        'totalCount': 3,
      });
      final convMedia = ConversationMediaItem.fromJson({
        'mediaId': 'cm1',
        'messageId': 'msg1',
        'senderId': 'u2',
        'senderDisplayName': 'Lan Anh',
        'url': 'https://cdn.example.com/img.jpg',
        'resourceType': 'Image',
        'createdAt': '2026-12-01T10:00:00Z',
      });
      final postMedia = PostMediaItem.fromJson({
        'id': 'pm1',
        'url': 'https://cdn.example.com/v.mp4',
        'resourceType': 'Video',
        'durationSeconds': 12.5,
      });
      final chatAttachment = MessageAttachment.fromJson({
        'mediaId': 'ca1',
        'url': 'https://cdn.example.com/report.docx',
        'resourceType': 'File',
        'originalFilename': 'report.docx',
        'sizeBytes': 50000,
      });

      expect(myItem.isFile, isTrue);
      expect(myItem.originalFilename, 'de-cuong.pdf');
      expect(usage.totalCount, 3);
      expect(convMedia.isImage, isTrue);
      expect(postMedia.isVideo, isTrue);
      expect(postMedia.durationSeconds, 12.5);
      expect(chatAttachment.isFile, isTrue);
      expect(chatAttachment.originalFilename, 'report.docx');
      expect(chatAttachment.sizeBytes, 50000);
    });
  });
}
