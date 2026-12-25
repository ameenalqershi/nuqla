import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../shared/money_text.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import '../trip_recovery.dart' show tripDue;
import '../trip_text.dart';
import '../viewed_trip.dart';
import 'rating_screens.dart';
import 'rider_journey.dart';
import 'trip_cancellation_screens.dart';
import 'trip_tracking_screens.dart';

/// The rider's running trip on the original 9, 32 to 36 and 50.
final class RiderTripScreens extends ScreenFeature {
  RiderTripScreens(
    this.shell,
    this.journey,
    this.viewed, {
    required this.ratings,
    required this.cancellation,
    this.tracking,
    this.contactText,
    this.safety = false,
    this.rebook,
  });

  final ScreenShell shell;
  final RiderJourney journey;
  final ViewedTrip viewed;
  final RatingScreens ratings;
  final TripCancellationScreens cancellation;
  final TripTrackingScreens? tracking;

  /// What the contact row says; null while safety is switched off.
  final String Function()? contactText;

  /// The safety screens open from the journey.
  final bool safety;

  /// Prices a new trip to the place of a finished one; null while booking is switched off.
  final Future<void> Function(BuildContext, Address)? rebook;

  static const _screens = {32, 33, 34, 35, 36, 9, 50};

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('trip-')) return null;
    final text = _text(key);
    return key == 'trip-map' && tracking != null ? tracking!.describe(original, text) : slotText(original, text);
  }

  String _text(String key) {
    final booking = journey.booking, trip = viewed.trip;
    if (key == 'trip-map') return 'خريطة غير حية';
    if (key == 'trip-status') {
      if (trip == null) return 'الرحلة غير متاحة';
      if (!viewed.fromHistory && booking?.error != null) return 'تعذر تحديث الحالة';
      return switch (trip.status) {
        'searching' => 'جاري البحث عن كابتن',
        'assigned' || 'arriving' => 'الكابتن في الطريق',
        'arrived' => 'وصل الكابتن',
        'inProgress' => 'الرحلة جارية',
        'completed' => 'مكتملة',
        'cancelled' => 'ألغيت الرحلة',
        'noShow' => 'بلاغ عدم حضور',
        _ => 'حالة غير متاحة',
      };
    }
    if (key == 'trip-refresh') return 'تحديث الحالة';
    if (key == 'trip-code') return booking?.code?.code ?? '—';
    if (trip == null) return '—';
    final vehicle = trip.vehicle;
    return switch (key) {
      'trip-quote' => '${trip.quote.categoryName} • ${moneyText(tripDue(trip))}',
      'trip-pickup' => trip.pickup.label,
      'trip-destination' => trip.destination.label,
      'trip-captain' => trip.captain?.displayName ?? '—',
      'trip-vehicle' => vehicle == null ? '—' : '${vehicle.make} ${vehicle.model} • ${vehicle.plate}',
      'trip-pickup-eta' =>
        tracking != null
            ? (tracking!.eta ?? 'الموقع أو المسار غير متاح')
            : trip.pickupEtaSeconds == null
            ? 'وقت الوصول غير متاح'
            : minutesText(wholeMinutes(trip.pickupEtaSeconds!)),
      'trip-dropoff-eta' =>
        tracking != null
            ? (tracking!.eta ?? 'الموقع أو المسار غير متاح')
            : trip.dropoffEtaSeconds == null
            ? 'وقت الوصول غير متاح'
            : minutesText(wholeMinutes(trip.dropoffEtaSeconds!)),
      'trip-date' => tripDateText(trip.bookedAt),
      'trip-total' => viewed.fromHistory && trip.finalFare == null ? '—' : moneyText(tripDue(trip)),
      'trip-info' => viewed.fromHistory ? 'عرض سجل الرحلة' : booking!.error ?? (trip.status == 'searching' ? 'نبحث عن أقرب كابتن مناسب لرحلتك' : 'وجدنا كابتنًا لرحلتك'),
      'trip-unavailable-action' => contactText?.call() ?? 'الخدمة غير متاحة',
      _ => '—',
    };
  }

  @override
  List<ScreenAction> actions(ScreenSpec screen, List<ScreenAction> shown) {
    final number = screen.number;
    if (!_screens.contains(number) || number == 9 && viewed.fromHistory) return shown;
    final trip = journey.booking?.trip;
    if (trip == null)
      return [
        for (final a in shown)
          if (a.target == null) a,
      ];
    switch (number) {
      case 34:
        return [
          for (final a in shown)
            if (a.target == 35 || safety && a.target == 57) a,
        ];
      case 9:
        return [
          for (final a in shown)
            if (a.target == null ||
                a.target == 56 && trip.status == 'completed' ||
                a.target == 4 && rebook != null && endedTripStatuses.contains(trip.status) ||
                a.target == 37 && ratings.eligible(trip))
              a,
        ];
      case 50:
        return shown;
    }
    final next = switch (number) {
      32 => 33,
      33 => 34,
      35 => 36,
      _ => 37,
    };
    return [
      for (final a in shown)
        if (a.target == next)
          ScreenAction(a.id, 'تحديث حالة الرحلة', a.rect, a.target, visible: a.visible)
        else if (a.target == null ||
            safety && (a.target == 41 || a.target == 57) ||
            a.target == 38 && cancellation.available)
          a,
    ];
  }

  @override
  void enter(BuildContext context, int screen) {
    if (screen == 2) unawaited(journey.recovery.clear(context));
    if (screen == 35) unawaited(_loadCode(context));
  }

  Future<void> _loadCode(BuildContext c) async {
    final booking = journey.booking;
    if (booking == null) return;
    await shell.whenIdle(booking, () => booking.busy);
    if (c.mounted && shell.here(c)) await booking.loadCode();
  }

  @override
  Set<int>? get pressScreens => _screens;

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    final booking = journey.booking, t = action.target;
    if (booking == null || !_screens.contains(screen)) return null;
    final status = booking.trip?.status;
    if (screen == 50 && t == 2 && (status == 'cancelled' || status == 'noShow')) {
      unawaited(Navigator.of(c).pushNamedAndRemoveUntil('/screen/2', (r) => false));
    } else if (booking.cancellationUnresolved) {
      shell.go(c, 38);
    } else if ((screen == 32 || screen == 33) && t == 38 && cancellation.available) {
      booking.resetCancellation();
      shell.go(c, 38);
    } else if (screen == 9 && t == 56 && status == 'completed') {
      final loaded = await booking.loadReceipt();
      if (!shell.here(c)) return true;
      loaded ? shell.go(c, 56) : shell.notice(c, booking.error ?? 'الإيصال غير متاح');
    } else if (screen == 9 && t == 4 && rebook != null && endedTripStatuses.contains(status)) {
      await rebook!(c, booking.trip!.destination);
    } else if (screen == 34 && t == 35 && status == 'arrived') {
      shell.go(c, 35);
    } else if (screen == 35 && t == null) {
      shell.go(c, 34, replace: true);
    } else if (const [32, 33, 35, 36].contains(screen) && const [33, 34, 36, 37].contains(t)) {
      await _refresh(c, screen);
    } else if (screen == 9 && t == null) {
      return false;
    } else {
      shell.notice(c, 'هذا الإجراء غير متاح بعد');
    }
    return true;
  }

  Future<void> _refresh(BuildContext c, int screen) async {
    final booking = journey.booking!;
    if (booking.busy || !shell.here(c)) return;
    final refreshed = await booking.refresh();
    if (!shell.here(c)) return;
    if (refreshed) {
      if (journey.follow(c, screen)) return;
      await tracking?.load(c, screen);
      if (c.mounted && shell.here(c)) shell.notice(c, 'لا جديد: ${_text('trip-status')}');
      return;
    }
    tracking?.clear();
    shell.redraw();
    shell.notice(c, booking.error ?? 'تعذر تحديث الرحلة');
  }

  /// One scheduled read of the running trip.
  Future<void> poll(BuildContext c, int screen, bool Function() current) async {
    final booking = journey.booking, trip = booking?.trip;
    if (booking == null ||
        trip == null ||
        booking.busy ||
        booking.unresolved ||
        booking.cancellationUnresolved ||
        booking.recoveryRequired)
      return;
    if (current() && journey.follow(c, screen)) return;
    final settling = trip.status == 'completed' && trip.paymentStatus == 'pending';
    if (endedTripStatuses.contains(trip.status) && !settling) return;
    final refreshed = await booking.refresh();
    if (!current() || !c.mounted) return;
    if (refreshed) {
      if (!journey.follow(c, screen)) await tracking?.load(c, screen);
    } else {
      tracking?.clear();
      shell.redraw();
    }
  }
}
