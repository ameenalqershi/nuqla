import 'package:nuqla_app/src/shared/app_clock.dart';
import 'package:flutter/foundation.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../authentication/application/auth_controller.dart';
import '../network/request_key.dart';
import '../shared/error_message.dart';

/// Offers and the coupon a rider is about to use, the captain's weekly goal, and
/// the catalogue staff manage. Every discount shown was computed by the server.
final class PromotionDesk extends ChangeNotifier {
  PromotionDesk(this.auth, this.client) : _session = auth.session { auth.addListener(_sessionChanged); }
  final AuthController auth;
  final NuqlaClient Function(Session) client;
  Session? _session;
  int _generation = 0;
  bool _disposed = false, busy = false, loaded = false;
  String? error;
  List<Promotion> offers = const [];
  /// The cities where this staff member may create an offer, as the server listed them:
  /// their own city, or every city for the owner. Empty for riders.
  List<String> cities = const [];
  /// The names of those cities, read with the offers; a city missing here is shown unnamed.
  Map<String, String> cityNames = const {};
  Incentive? goal;
  CaptainPerformance? performance;
  Referral? invitation;
  /// The code the rider applied, kept until it is used, refused or replaced.
  String? code;
  /// What the server answered for each quote; null means the code does not apply to it.
  final Map<String, Money?> _discounts = {};
  (String key, String body)? _sent;

  bool _role(String role) => !_disposed && !auth.busy && !auth.restoring && _session != null && identical(_session, auth.session) && _session!.role == role;
  bool may(String permission) => _role('control') && _session!.permissions.contains(permission);
  bool get canRead => _role('rider') || may('eng-01.listPromotions');
  bool get canCreate => canRead && may('eng-01.createPromotion');
  bool get canUpdate => canRead && may('eng-01.updatePromotion');

  Future<bool> loadOffers() async => canRead && await _run((api) async {
    final all = <Promotion>[];
    List<String>? places;
    String? cursor;
    do {
      final page = await api.listPromotions(cursor: cursor, limit: 100);
      if (page.nextCursor != null && page.nextCursor == cursor) throw const FormatException('Repeated promotion cursor');
      all.addAll(page.items);
      places ??= page.cityIds;
      cursor = page.nextCursor;
    } while (cursor != null);
    final names = <String, String>{};
    if (may('cus-02.listCities') && (places?.isNotEmpty ?? false)) {
      // Names only help staff choose; the offers still open when they cannot be read.
      try {
        String? next;
        do {
          final page = await api.listCities(cursor: next, limit: 100);
          if (page.nextCursor != null && page.nextCursor == next) break;
          for (final c in page.items) { names[c.id] = c.name; }
          next = page.nextCursor;
        } while (next != null);
      } on ApiException catch (_) {}
    }
    // Running offers first, then the newest.
    final now = appClock.now().toUtc();
    int rank(Promotion p) => !p.validTo.isAfter(now) ? 2 : p.enabled ? 0 : 1;
    all.sort((a, b) => rank(a) != rank(b) ? rank(a) - rank(b) : b.validFrom.compareTo(a.validFrom));
    return () { offers = List.unmodifiable(all); cities = List.unmodifiable(places ?? const <String>[]); cityNames = Map.unmodifiable(names); loaded = true; };
  });

  /// Where a new offer goes: a staff member of one city uses that city, the owner the first city listed.
  /// Null when the staff member may not place an offer anywhere.
  String? get newOfferCity => cities.firstOrNull;

  /// The name staff read for [id].
  String cityName(String id) => cityNames[id] ?? 'مدينة غير مسمّاة';

  Future<bool> loadGoal() async => _role('captain') && await _run((api) async {
    final page = await api.listIncentives(limit: 1);
    CaptainPerformance? work;
    // The goal is shown even when the level cannot be read.
    try { work = await api.getCaptainPerformance(); } on ApiException catch (_) {}
    return () { performance = work; goal = page.items.firstOrNull; loaded = true; };
  });

  Future<bool> loadInvitation() async => _role('rider') && await _run((api) async {
    final value = await api.getReferral();
    if (Uri.tryParse(value.shareUrl)?.scheme != 'https') throw const FormatException('Invalid invitation link');
    return () => invitation = value;
  });

  /// False with [error] when the server refuses the code.
  Future<bool> apply(String typed) async {
    String? refused;
    final done = _role('rider') && await _run((api) async {
      final result = await api.checkCoupon(body: CouponCheck(code: typed));
      return () {
        if (result.eligible) { code = typed; _discounts.clear(); } else { refused = _refusal(result.reasonCode); }
      };
    });
    // What is not an offer may be the invitation code of a friend.
    if (done && refused == _refusal('coupon_not_found')) {
      var friend = false;
      await _run((api) async {
        try { await api.redeemReferral(body: ReferralRedemption(code: typed)); friend = true; } on ApiException catch (e) { if (e.statusCode == 409) refused = errorMessage(e); }
        return () {};
      });
      if (friend) refused = 'سُجّلت دعوة صديقك';
    }
    if (refused != null) { error = refused; _tell(); }
    return done && refused == null;
  }

  static String _refusal(String? reason) => switch (reason) {
    'coupon_not_found' => 'رمز الخصم غير صحيح', 'coupon_inactive' => 'هذا العرض غير متاح الآن',
    'coupon_ineligible' => 'هذا العرض لأول رحلة فقط', 'coupon_quota_exhausted' => 'انتهت مرات استخدام هذا الرمز',
    _ => 'رمز الخصم لا ينطبق',
  };

  void forget() { if (code == null) return; code = null; _discounts.clear(); _tell(); }

  Money? discountFor(FareQuote? quote) => code == null || quote == null ? null : _discounts[quote.id];
  bool checked(FareQuote quote) => code == null || _discounts.containsKey(quote.id);

  /// Asks the server what the applied code takes off each of these fares.
  Future<bool> price(List<FareQuote> quotes) async {
    final applied = code;
    if (applied == null) return true;
    return _role('rider') && await _run((api) async {
      final found = <String, Money?>{};
      for (final quote in quotes) {
        final result = await api.checkCoupon(body: CouponCheck(code: applied, quoteId: quote.id));
        final discount = result.discount;
        if (result.eligible && (discount == null || discount.currency != 'YER' || discount.minorUnits < 0 || discount.minorUnits > quote.amount.minorUnits)) {
          throw const FormatException('Invalid coupon discount');
        }
        found[quote.id] = result.eligible && discount!.minorUnits > 0 ? discount : null;
      }
      return () { if (code == applied) _discounts.addAll(found); };
    });
  }

  Future<bool> save(PromotionInput input, {Promotion? editing}) async {
    if (editing == null ? !canCreate : !canUpdate) return false;
    final body = input.toJson().toString();
    // A lost reply is repeated as the same command.
    if (_sent?.$2 != body) _sent = (newRequestKey(), body);
    final done = await _run((api) async {
      try {
        editing == null ? await api.createPromotion(body: input, idempotencyKey: _sent!.$1)
            : await api.updatePromotion(id: editing.id, ifMatch: '${editing.version}', body: input);
      } on ApiException catch (e) {
        if (e.statusCode < 500) _sent = null;
        rethrow;
      }
      return () => _sent = null;
    });
    // The list is reread either way: another employee may have changed the offer.
    final failure = error;
    await loadOffers();
    if (failure != null) { error = failure; _tell(); }
    return done;
  }

  Future<bool> _run(Future<VoidCallback> Function(NuqlaClient) work) async {
    final session = _session;
    if (_disposed || session == null || !identical(session, auth.session)) return false;
    final generation = ++_generation;
    busy = true; error = null; _tell();
    try {
      final apply = await work(client(session));
      if (_disposed || generation != _generation) return false;
      apply();
      return true;
    } catch (e) {
      if (!_disposed && generation == _generation) error = errorMessage(e);
      return false;
    } finally {
      if (!_disposed && generation == _generation) { busy = false; _tell(); }
    }
  }

  void notify() => _tell();
  void _tell() { if (!_disposed) notifyListeners(); }

  void _sessionChanged() {
    final value = auth.busy || auth.restoring ? null : auth.session;
    if (_disposed || identical(value, _session)) return;
    _session = value; ++_generation;
    offers = const []; cities = const []; cityNames = const {}; loaded = false; goal = null; invitation = null; code = null; _discounts.clear(); _sent = null; busy = false; error = null;
    notifyListeners();
  }

  @override
  void dispose() { _disposed = true; ++_generation; auth.removeListener(_sessionChanged); super.dispose(); }
}
