import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';

import 'package:comink_mobile/core/i18n/app_localizations.dart';
import 'package:comink_mobile/features/feed/data/feed_providers.dart';
import 'package:comink_mobile/features/feed/domain/post.dart';
import 'package:comink_mobile/features/feed/presentation/feed_page.dart';
import 'package:comink_mobile/features/feed/presentation/post_reactions_widgets.dart';
import 'package:comink_mobile/features/locket/data/locket_providers.dart';
import 'package:comink_mobile/features/notifications/data/notification_providers.dart';

Widget _app(Widget home, FeedHistory feed) => ProviderScope(
      overrides: [
        feedProvider.overrideWith((ref) async => feed),
        locketsProvider.overrideWith((ref) async => const []),
        notificationsProvider.overrideWith((ref) async => []),
      ],
      child: MaterialApp(
        locale: const Locale('vi'),
        localizationsDelegates: AppLocalizations.localizationsDelegates,
        supportedLocales: AppLocalizations.supportedLocales,
        home: home,
      ),
    );

Post _post(String id, String content) => Post(
      id: id,
      author: const PostAuthor(id: 'u1', userName: 'an.demo', displayName: 'An Nguyễn'),
      content: content,
      visibility: 'Public',
      media: const [],
      likeCount: 0,
      commentCount: 0,
      shareCount: 0,
      likedByMe: false,
      isMine: true,
      createdAt: DateTime(2026, 10, 27),
    );

void main() {
  testWidgets('Bảng tin rỗng hiện empty state', (tester) async {
    await tester.pumpWidget(
      _app(
        const FeedPage(),
        const FeedHistory(posts: [], nextCursor: null, hasMore: false),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Bảng tin'), findsOneWidget);
    expect(find.textContaining('Chưa có bài viết nào'), findsOneWidget);
  });

  testWidgets('Bảng tin hiện bài viết và nút tải thêm khi còn trang', (tester) async {
    await tester.pumpWidget(
      _app(
        const FeedPage(),
        FeedHistory(
          posts: [_post('p1', 'Nội dung thử')],
          nextCursor: 'next-page',
          hasMore: true,
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('COMINK LOCKET'), findsOneWidget);
    expect(find.text('Nội dung thử'), findsOneWidget);
    await tester.scrollUntilVisible(find.text('Tải thêm bài viết'), 200);
    await tester.pumpAndSettle();
    expect(find.text('Tải thêm bài viết'), findsOneWidget);
  });

  test('Post.fromJson và PostReactionsPage.fromJson parse đúng cảm xúc bài viết', () {
    final post = Post.fromJson({
      'id': 'p2',
      'author': {'id': 'u1', 'userName': 'an', 'displayName': 'An'},
      'content': 'Bài có cảm xúc',
      'visibility': 'Public',
      'media': [],
      'likeCount': 2100,
      'commentCount': 25,
      'shareCount': 55,
      'likedByMe': true,
      'myReaction': 'Haha',
      'reactionSummary': [
        {'type': 'Haha', 'count': 1080},
        {'type': 'Like', 'count': 1000},
        {'type': 'Love', 'count': 20},
      ],
      'isMine': false,
      'createdAt': '2026-12-20T10:00:00Z',
    });

    expect(post.activeReaction, 'Haha');
    expect(post.reactionSummary.length, 3);
    expect(post.reactionSummary.first.type, 'Haha');
    expect(post.reactionSummary.first.count, 1080);

    final page = PostReactionsPage.fromJson({
      'totalCount': 2100,
      'counts': [
        {'type': 'Haha', 'count': 1080},
        {'type': 'Like', 'count': 1000},
      ],
      'items': [
        {
          'user': {
            'id': 'u2',
            'userName': 'binh',
            'displayName': 'Bình Trần',
            'relationship': {'friendship': 'None', 'following': false, 'followedBy': false},
          },
          'reactionType': 'Like',
          'createdAt': '2026-12-20T10:05:00Z',
        },
      ],
      'nextCursor': 'cursor-1',
      'hasMore': true,
    });

    expect(page.totalCount, 2100);
    expect(page.counts.first.type, 'Haha');
    expect(page.items.single.user.relationship.friendship, 'None');
    expect(page.hasMore, isTrue);
    expect(formatCompactCount(2100, 'vi'), '2,1K');
    expect(formatCompactCount(1000, 'en'), '1K');
    expect(formatCompactCount(55, 'vi'), '55');
  });
}
