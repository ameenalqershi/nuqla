import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/session_gate.dart';
import '../../shell/slot_text.dart';
import '../trip_rating_controller.dart';
import '../viewed_trip.dart';

/// Rating the other person on the original rider 37 and captain 28, and the
/// ratings a captain received on 50.
final class RatingScreens extends ScreenFeature {
  RatingScreens(this.shell, this.ratings, this.viewed, SessionGate gate) {
    gate.follow((_) => shell.fields.forget('rating-comment'));
  }

  final ScreenShell shell;

  /// Null while ratings are switched off.
  final TripRatingController? ratings;
  final ViewedTrip viewed;

  int get _screen => shell.role == 'rider' ? 37 : 28;

  bool eligible(Trip? trip) => ratings?.eligible(trip) == true;

  /// Prepares the rating of [trip]; false when it cannot be rated.
  bool open(BuildContext c, Trip? trip) {
    final x = ratings;
    if (x == null || trip == null || !x.eligible(trip) || !shell.here(c)) return false;
    if (x.trip?.id != trip.id) shell.field('rating-comment').clear();
    return x.open(trip);
  }

  @override
  Widget? value(String key, Text original) {
    final x = ratings;
    return switch (key) {
      'rating-stars' => _stars(original),
      'rating-comment' => shell.input(
        key,
        original,
        length: 1000,
        hint: 'اختياري',
        enabled: x?.trip != null && !x!.busy && !x.locked,
      ),
      'rating-send' => slotText(
        original,
        x?.busy == true
            ? 'جارٍ الإرسال'
            : x?.locked == true
            ? 'إعادة المحاولة'
            : 'إرسال التقييم',
      ),
      _ when key.startsWith('received-') => slotText(original, _received(key)),
      _ => null,
    };
  }

  /// Wide enough for a finger; the touch areas cover the whole drawn card.
  static const double _starWidth = 44, _starsRight = 352;
  static const _starIds = ['rating-star-1', 'rating-star-2', 'rating-star-3', 'rating-star-4', 'rating-star-5'];

  Widget _stars(Text original) {
    final ratings = this.ratings;
    if (ratings == null || ratings.trip == null) return slotText(original, '☆☆☆☆☆');
    return Row(
      mainAxisAlignment: MainAxisAlignment.end,
      textDirection: TextDirection.ltr,
      children: [
        for (var n = 1; n <= 5; n++)
          SizedBox(
            width: _starWidth,
            child: Text(
              n <= ratings.score ? '★' : '☆',
              style: original.style?.copyWith(fontSize: 22),
              textAlign: TextAlign.center,
              textDirection: TextDirection.ltr,
              textHeightBehavior: original.textHeightBehavior,
            ),
          ),
      ],
    );
  }

  String _received(String key) {
    final ratings = this.ratings;
    final index = int.tryParse(key.split('-').last) ?? -1;
    final rows = ratings?.rows ?? const <ReceivedRating>[];
    if (index < 0 || index >= rows.length)
      return key.startsWith('received-score-')
          ? '—'
          : index == 0
          ? (ratings?.listBusy == true ? 'جارٍ التحميل' : ratings?.listError ?? 'لا توجد تقييمات')
          : '';
    final row = rows[index];
    return key.startsWith('received-score-') ? '★' * row.score + '☆' * (5 - row.score) : row.comment ?? 'بدون ملاحظات';
  }

  void _leave(BuildContext c) {
    ratings?.abandon();
    shell.field('rating-comment').clear();
    if (shell.role == 'captain')
      Navigator.of(c).pushNamedAndRemoveUntil('/screen/1', (r) => false);
    else if (Navigator.of(c).canPop())
      Navigator.of(c).pop();
    else
      shell.go(c, 9, replace: true);
  }

  /// Everything is ready but the stars.
  bool get _unstarred => ratings?.trip != null && !ratings!.busy && !ratings!.locked && ratings!.score == 0;

  Future<void> _submit(BuildContext c) async {
    final ratings = this.ratings;
    if (_unstarred && shell.here(c)) return shell.notice(c, 'اختر عدد النجوم أولًا');
    if (ratings == null || !ratings.canSubmit || !shell.here(c)) return;
    final ok = await ratings.submit(shell.text('rating-comment'));
    if (!shell.here(c)) return;
    if (ok) {
      shell.notice(c, 'تم إرسال التقييم');
      _leave(c);
    } else {
      shell.notice(c, ratings.error ?? 'تعذر إرسال التقييم');
      // The server already holds a rating of this trip, so nothing is left to send.
      if (ratings.settled) _leave(c);
    }
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) => ratings == null || screen.number != _screen
      ? shown
      : [
          for (final a in shown)
            if (a.target == null ? !ratings!.busy : ratings!.canSubmit || _unstarred) a,
          if (ratings!.trip != null)
            for (final (i, id) in _starIds.indexed)
              ScreenAction(
                id,
                ratings!.score == i + 1 ? '${i + 1} من 5، مختار' : '${i + 1} من 5',
                Rect.fromLTWH(_starsRight - _starWidth * (5 - i), 126, _starWidth, 75),
                _screen,
              ),
        ];

  @override
  Future<void>? refresh(BuildContext context, int screen) => screen == 50 && shell.role == 'captain' && ratings?.atTop == true ? ratings!.loadReceived() : null;

  @override
  void enter(BuildContext context, int screen) {
    if (shell.role == 'captain' && screen == 50) unawaited(ratings?.loadReceived());
  }

  @override
  Set<int>? get pressScreens => shell.role == 'rider' ? const {9, 37} : const {11, 28, 53};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (ratings == null) return null;
    final t = action.target;
    if (screen == _screen) {
      final star = _starIds.indexOf(action.id);
      if (star >= 0) {
        ratings!.choose(star + 1);
        return true;
      }
      t == null ? _leave(c) : await _submit(c);
      return true;
    }
    if (shell.role == 'rider') {
      if (screen != 9 || t != 37) return null;
      if (open(c, viewed.trip)) shell.go(c, 37);
      return true;
    }
    return screen == 53 && t == 11 || screen == 11 && t == 50 ? false : null;
  }

  @override
  bool hasBelow(int screen) => shell.role == 'captain' && screen == 50 && ratings?.hasNext == true;

  @override
  Future<bool> swipe(BuildContext c, int screen, double velocity) async {
    final x = ratings;
    if (shell.role != 'captain' || screen != 50 || x == null) return false;
    if (velocity.abs() >= 100 && shell.here(c)) await (velocity < 0 ? x.next() : x.previous());
    return true;
  }
}
