import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';
import '../../device_location/rider_device_pickup.dart';
import '../../pricing/application/fare_options_controller.dart';
import '../../pricing/presentation/rider_fare_slots.dart';
import '../../promotions/promotion_desk.dart';
import '../../shared/error_message.dart';
import '../../shared/numbers.dart';
import '../../shell/screen_feature.dart';
import '../../shell/screen_shell.dart';
import '../../shell/slot_text.dart';
import 'rider_journey.dart';

/// Offers for one trip on the original rider 4 to 6 and 42, and booking one.
final class FareScreens extends ScreenFeature {
  FareScreens(
    this.shell,
    this.journey, {
    this.slots,
    this.confirmedPickup,
    this.device,
    this.promotions,
    required this.choosePickup,
    this.ensureName,
  }) {
    if (slots == null) return;
    var known = shell.auth.session;
    shell.onSessionChange(() {
      final session = shell.auth.busy ? null : shell.auth.session;
      if (shell.disposed || identical(session, known)) return;
      known = session;
      clear();
    });
  }

  final ScreenShell shell;
  final RiderJourney journey;

  /// Null while offers are switched off.
  final RiderFareSlots? slots;

  /// The pickup point of this session when the phone's location is not used.
  final Future<Address?> Function(Session)? confirmedPickup;
  final RiderDevicePickup? device;
  final PromotionDesk? promotions;
  final Future<void> Function(BuildContext, Address? destination) choosePickup;

  /// Asks a new rider for a name; false when none was given.
  final Future<bool> Function(BuildContext)? ensureName;
  bool _naming = false;

  Address? _pickup, _destination;
  (Address, Address)? get ends => _pickup == null || _destination == null ? null : (_pickup!, _destination!);
  int _generation = 0;
  bool _loading = false;

  FareOptionsController? get _fare => slots?.controller;

  void clear() {
    ++_generation;
    _loading = false;
    _pickup = null;
    _destination = null;
    _fare?.reset();
  }

  @override
  Widget? value(String key, Text original) {
    if (!key.startsWith('fare-')) return null;
    if (key.startsWith('fare-empty-')) {
      if (!_loading && slots?.showNoVehicles == true) return slotText(original, original.data ?? '—');
      final title = _loading ? 'جارٍ البحث' : 'تعذر جلب العروض';
      return slotText(original, key == 'fare-empty-title' ? title : 'أعد المحاولة بعد التحقق من الموقع والخدمة');
    }
    final screen = int.tryParse(key.split('-').last), booking = journey.booking;
    return slotText(original, switch (key) {
      'fare-pickup' => _pickup?.label ?? '—',
      'fare-destination' => _destination?.label ?? '—',
      'fare-payment' =>
        booking == null
            ? 'الدفع غير متاح'
            : booking.cashConfirmed
            ? booking.cash!.label
            : 'اختر طريقة الدفع',
      _ when screen != null && key.startsWith('fare-price-') =>
        slots?.priceText(screen, discount: promotions?.discountFor(slots!.quoteForScreen(screen))) ?? '—',
      // Staff may rename a category; the drawn name stands for one without an offer.
      _ when screen != null && key.startsWith('fare-name-') => slots?.quoteForScreen(screen)?.categoryName ?? original.data ?? '—',
      _ when screen != null && key.startsWith('fare-eta-') => _eta(screen),
      _ => '—',
    });
  }

  String _eta(int screen) {
    final eta = slots?.etaText(screen) ?? '—', desk = promotions, quote = slots?.quoteForScreen(screen);
    if (desk?.code == null || quote == null || !desk!.checked(quote)) return eta;
    final discount = desk.discountFor(quote);
    return discount == null ? '$eta • الرمز لا ينطبق' : '$eta • بعد خصم ${plainNumber(discount.minorUnits, 2)}';
  }

  bool _current(BuildContext c, int generation, Session session) =>
      shell.here(c) && generation == _generation && identical(shell.auth.session, session);

  /// Prices the trip to [destination] and opens the first available offer.
  Future<void> load(BuildContext c, Address destination, {bool replace = false}) async {
    final controller = _fare, session = shell.auth.session;
    if (controller == null || session == null || session.role != 'rider' || shell.auth.busy || _loading) return;
    if (!await journey.recovery.clear(c)) return;
    if (!c.mounted || journey.returnToRunning(c)) return;
    if (journey.booking?.unresolved == true) {
      shell.notice(c, 'تحقق من نتيجة الحجز السابق أولاً');
      return;
    }
    clear();
    final generation = _generation;
    _destination = destination;
    _loading = true;
    try {
      final pickup = device != null ? device!.confirmed(session) : await confirmedPickup!(session);
      if (!_current(c, generation, session)) return;
      if (pickup == null || pickup.id == destination.id || pickup.point == destination.point) {
        if (device == null) {
          shell.notice(c, 'حدد نقطة انطلاق مختلفة أولاً');
        } else {
          _loading = false;
          await choosePickup(c, destination);
        }
        return;
      }
      _pickup = pickup;
      await controller.load(FareRequest(pickup: pickup, destination: destination));
      if (!_current(c, generation, session)) return;
      if (controller.error != null) {
        shell.notice(c, controller.error!);
        return;
      }
      await _open(c, controller, () => _current(c, generation, session), replace: replace);
    } catch (e) {
      if (_current(c, generation, session)) {
        controller.reset();
        shell.notice(c, errorMessage(e));
      }
    } finally {
      if (!shell.disposed && generation == _generation) {
        _loading = false;
        shell.redraw();
      }
    }
  }

  Future<void> _open(
    BuildContext c,
    FareOptionsController controller,
    bool Function() current, {
    required bool replace,
  }) async {
    final offers = slots!;
    if (offers.hasUnmappedOptions) {
      shell.notice(c, 'فئات الرحلات غير مهيأة');
      return;
    }
    final screen = offers.firstAvailableScreen;
    if (screen == null) {
      if (offers.showNoVehicles) {
        shell.go(c, 42, replace: replace);
      } else {
        shell.notice(c, 'انتهت صلاحية العروض، أعد البحث');
      }
      return;
    }
    final desk = promotions;
    if (desk?.code != null && !await desk!.price(controller.quotes) && current()) {
      if (c.mounted) shell.notice(c, desk.error ?? 'تعذر التحقق من رمز الخصم. الأسعار دون خصم');
    }
    if (c.mounted && current()) shell.go(c, screen, replace: replace);
  }

  @override
  Set<int>? get pressScreens => const {4, 5, 6, 42};

  @override
  Future<bool?> activate(BuildContext c, int screen, ScreenAction action) async {
    if (slots == null) return null;
    final t = action.target;
    if (screen == 42) {
      if (t == null) {
        clear();
        return false;
      }
      if (t == 32 && _destination != null) {
        await load(c, _destination!, replace: true);
      } else if (t == 20 && device != null && _destination != null) {
        await choosePickup(c, _destination);
      } else {
        shell.notice(c, 'تغيير نقطة الانطلاق يتطلب تحديد الموقع');
      }
      return true;
    }
    if (!const [4, 5, 6].contains(screen)) return null;
    final booking = journey.booking, unresolved = booking?.unresolved == true;
    if (t == null) {
      if (unresolved) {
        shell.notice(c, 'أعد تأكيد الحجز للتحقق من نتيجة الطلب');
        return true;
      }
      clear();
      return false;
    }
    if (booking != null && t == 32) {
      await _book(c, screen);
    } else if (booking != null && t == 22) {
      unresolved ? shell.notice(c, 'تحقق من نتيجة الحجز السابق أولاً') : shell.go(c, 22);
    } else if (!const [4, 5, 6].contains(t)) {
      shell.notice(c, 'الحجز والدفع غير متاحين بعد');
    } else if (unresolved) {
      shell.notice(c, 'تحقق من نتيجة الحجز أولاً');
    } else if (slots!.selectScreen(t)) {
      shell.go(c, t, replace: true);
    } else {
      shell.notice(
        c,
        slots!.notOffered(t) ? 'هذه الفئة غير متاحة لرحلتك الآن' : 'انتهت صلاحية العرض. اضغط «تأكيد الحجز» لتجديد الأسعار',
      );
    }
    return true;
  }

  Future<void> _book(BuildContext c, int screen) async {
    final booking = journey.booking!, desk = promotions;
    final bool booked;
    if (booking.unresolved) {
      booked = await booking.retryBooking();
    } else {
      if (booking.cashConfirmed && ensureName != null) {
        if (_naming) return;
        _naming = true;
        final named = await ensureName!(c).whenComplete(() => _naming = false);
        if (!named || !c.mounted || !shell.here(c)) return;
      }
      // Read after the question: an offer may expire while the name is written.
      final quote = slots!.quoteForScreen(screen), pickup = _pickup, destination = _destination;
      if (quote == null || pickup == null || destination == null) {
        // An old pickup is confirmed again on the map before new prices are asked for.
        final session = shell.auth.session, moved = device != null && (session == null || device!.confirmed(session) == null);
        shell.notice(c, moved ? 'انتهت صلاحية العرض. أكّد نقطة الانطلاق لتجديد الأسعار' : 'انتهت صلاحية العرض، ونجدد الأسعار الآن');
        if (destination != null) await load(c, destination, replace: true);
        return;
      }
      if (!booking.cashConfirmed) {
        shell.go(c, 22);
        return;
      }
      // Never book at a price the rider has not seen.
      if (desk != null && !desk.checked(quote)) {
        final priced = await desk.price([quote]);
        if (shell.here(c)) {
          shell.notice(
            c,
            priced ? 'راجع السعر بعد التحقق من الرمز ثم أكد الحجز' : desk.error ?? 'تعذر التحقق من رمز الخصم',
          );
        }
        return;
      }
      final discount = desk?.discountFor(quote);
      booked = await booking.book(
        quote,
        pickup,
        destination,
        couponCode: discount == null ? null : desk!.code,
        couponDiscount: discount,
      );
    }
    if (booked || booking.couponRefused) desk?.forget();
    if (!shell.here(c)) return;
    final next = journey.screen;
    if (booked && next != null) {
      device?.clear();
      clear();
      shell.go(c, next, replace: true);
    } else {
      shell.notice(c, booking.error ?? 'تعذر تأكيد الحجز');
    }
  }
}
