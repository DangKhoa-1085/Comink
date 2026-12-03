import 'package:comink_mobile/features/friends/domain/friends_models.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  test('Relationship và BlockedUser parse đúng cờ chặn người dùng', () {
    final relationship = Relationship.fromJson({
      'friendship': 'None',
      'following': false,
      'followedBy': false,
      'isBlockedByMe': true,
      'isBlockingMe': false,
    });
    final blocked = BlockedUser.fromJson({
      'id': 'u-blocked',
      'userName': 'minh_khoi',
      'displayName': 'Minh Khôi',
      'avatarUrl': 'https://cdn.example.com/a.jpg',
      'blockedAt': '2026-12-01T12:00:00Z',
    });

    expect(relationship.isBlockedByMe, isTrue);
    expect(relationship.isBlockingMe, isFalse);
    expect(blocked.id, 'u-blocked');
    expect(blocked.userName, 'minh_khoi');
    expect(blocked.displayName, 'Minh Khôi');
    expect(blocked.avatarUrl, 'https://cdn.example.com/a.jpg');
  });
}
