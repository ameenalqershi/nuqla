import 'dart:math';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';

import 'live.dart';

final _random = Random.secure();
String newNumber() => '77${_random.nextInt(9000000) + 1000000}';
String digits(int count) => [for (var i = 0; i < count; i++) _random.nextInt(9) + 1].join();

/// The steps people take in the original screens, for every live test.
extension Journeys on WidgetTester {
  Future<String> riderSignsIn(Phone rider, {String? number}) async {
    final phone = number ?? newNumber();
    await touch(rider, 'rider-01-fig-19:1974');
    await write(rider, 'phone', phone);
    await touch(rider, 'rider-11-fig-19:1976');
    await seeScreen(rider, 12);
    await write(rider, 'otp', await Live.server.smsCode('+967$phone'));
    await touch(rider, 'rider-12-fig-19:1978');
    await seeScreen(rider, 2);
    return phone;
  }

  Future<String> captainSignsIn(Phone captain, {String? number, int lands = 23}) async {
    final phone = number ?? newNumber();
    await write(captain, 'phone', phone);
    await touch(captain, 'captain-44-fig-32:2750');
    await until(() => captain.deps.auth.challenge != null, 'the sign-in code', on: captain);
    await write(captain, 'otp', await Live.server.smsCode('+967$phone'));
    await touch(captain, 'captain-44-fig-32:2750');
    await seeScreen(captain, lands);
    return phone;
  }

  Future<void> ownerSignsIn(Phone control) async {
    await write(control, 'admin-email', Live.server.adminEmail);
    await write(control, 'admin-secret', Live.server.adminPassword);
    await touch(control, 'control-38-fig-19:2412');
    await see(control, control.text('رمز تطبيق المصادقة'));
    await write(control, 'admin-code', await Live.server.adminCode());
    await touch(control, 'control-38-fig-19:2412');
    await seeScreen(control, 1);
  }

  /// Chooses a photo, and accepts the expiry date the calendar offers.
  Future<void> _photo(Phone captain, String button) async {
    await touch(captain, button);
    await touch(captain, 'document-image-gallery');
  }

  /// [later] picks the middle of the next month, instead of the first day the calendar offers.
  Future<void> accepts(Phone captain, {bool later = false}) async {
    await see(captain, captain.type(DatePickerDialog));
    if (later) {
      await touchOn(captain, find.descendant(of: captain.type(DatePickerDialog), matching: find.byIcon(Icons.chevron_right)));
      final day = captain.text('15');
      await until(() => day.evaluate().length + captain.text('١٥').evaluate().length == 1, 'the next month', on: captain);
      await touchOn(captain, day.evaluate().isEmpty ? captain.text('١٥') : day);
    }
    final ok = captain.text('OK');
    await touchOn(captain, ok.evaluate().isEmpty ? captain.text('حسنًا') : ok);
    await until(() => captain.type(DatePickerDialog).evaluate().isEmpty, 'the calendar to close', on: captain);
  }

  /// Screens 23, 24, 25, 16 and 34: name, identity, vehicle and its papers. They end next month,
  /// except the licence when it [endsTomorrow].
  Future<String> captainJoins(Phone captain, {required String name, String category = 'اقتصادي', bool endsTomorrow = false}) async {
    final phone = await captainSignsIn(captain);
    await see(captain, captain.text('+967$phone'));
    await write(captain, 'captain-join-name', name);
    await touch(captain, 'captain-23-fig-19:2190');
    await seeScreen(captain, 24);
    await write(captain, 'captain-join-number', digits(11));
    for (final (i, button) in ['captain-24-identity', 'captain-24-license'].indexed) {
      await _photo(captain, button);
      await accepts(captain, later: !endsTomorrow || i == 0);
      await until(() => captain.containing('تم الاختيار').evaluate().length == i + 1, 'the photo', on: captain);
    }
    await touch(captain, 'captain-24-fig-19:2192');
    await seeScreen(captain, 25, within: const Duration(seconds: 60));
    for (final MapEntry(:key, :value) in {'make': 'هيونداي', 'model': 'أكسنت', 'plate': digits(6), 'year': '2021'}.entries) {
      await write(captain, 'captain-vehicle-$key', value);
    }
    await touch(captain, 'captain-25-fig-32:2716');
    await touchOn(captain, captain.text(category));
    final color = captain.key('vehicle-color');
    await see(captain, color);
    await enterText(color, 'أبيض');
    await pump(const Duration(milliseconds: 100));
    await touch(captain, 'vehicle-details-save');
    await seeScreen(captain, 16);
    for (final paper in ['captain-16-fig-19:2180', 'captain-16-fig-19:2182']) {
      await touch(captain, paper);
      await seeScreen(captain, 34);
      await touch(captain, 'captain-34-expiry');
      await accepts(captain, later: true);
      await _photo(captain, 'captain-34-image');
      await see(captain, captain.text('تم اختيار الصورة'));
      await touch(captain, 'captain-34-fig-19:2200');
      await seeScreen(captain, 16, within: const Duration(seconds: 60));
    }
    return phone;
  }

  /// Screens 26, 6, 68 and 8: every file is opened, then papers, vehicle and captain are approved.
  /// With [decide] false it stops before the last press.
  Future<void> ownerApproves(Phone control, String name, {bool decide = true}) async {
    await touch(control, 'control-01-fig-19:2431');
    await touch(control, 'control-26-fig-19:2368');
    await touch(control, 'control-06-fig-32:2822');
    await see(control, control.text(name));
    await touch(control, 'control-68-fig-32:2948');
    await seeScreen(control, 8);
    Future<void> read(int row) async {
      await touch(control, 'control-08-document-$row');
      await see(control, control.key('document-file-viewer'));
      await touchOn(control, control.text('إغلاق'));
    }

    for (var row = 0; row < 3; row++) {
      await read(row);
    }
    // The fourth paper is on the next page, and the screen says so.
    await see(control, control.text('اسحب لأعلى لبقية الوثائق'));
    await swipeUp(control);
    await until(() => control.key('control-08-document-1').evaluate().isEmpty, 'the second page', on: control);
    await read(0);
    if (!decide) return;
    await touch(control, 'control-08-fig-32:2828');
    await seeScreen(control, 49, within: const Duration(seconds: 40));
  }

  Future<void> captainGoesOnline(Phone captain) async {
    await touch(captain, 'captain-53-fig-32:2676');
    await seeScreen(captain, 21);
    await see(captain, captain.text('لن تصلك طلبات حتى تبدأ العمل'));
    await touch(captain, 'captain-21-fig-19:2120');
    await seeScreen(captain, 1);
    await see(captain, captain.text('أنت متصل'));
  }

  /// Screens 2, 29, 20, 4 and 22: from where the phone stands, in cash.
  Future<void> riderBooks(Phone rider, {String to = 'باب اليمن', String? newName, bool paysAsBefore = false}) async {
    await riderPrices(rider, to: to, paysAsBefore: paysAsBefore);
    await touch(rider, 'rider-04-fig-19:2058');
    if (newName != null) {
      // A new rider has no name yet: the app asks for it here, and then books.
      await see(rider, rider.text('ما اسمك؟'));
      await enterText(rider.key('change-value'), newName);
      await touch(rider, 'change-next');
    }
    await seeScreen(rider, 32);
  }

  /// The same screens up to the last press, which books. An app that stayed open since the last booking
  /// [paysAsBefore] and does not ask for the way to pay.
  Future<void> riderPrices(Phone rider, {String to = 'باب اليمن', bool paysAsBefore = false}) async {
    await touch(rider, 'rider-02-fig-19:1982');
    await write(rider, 'query', to);
    await touch(rider, 'design-search-submit');
    await see(rider, rider.containing('$to، صنعاء'));
    await touch(rider, 'rider-29-fig-19:2046');
    await seeScreen(rider, 20);
    // The page reads the phone's position by itself; the rider confirms the address.
    await see(rider, rider.containing('الزبيري'));
    await touch(rider, 'rider-20-fig-19:2038');
    await seeScreen(rider, 4);
    if (paysAsBefore) return;
    await touch(rider, 'rider-04-fig-19:2058');
    await seeScreen(rider, 22);
    await touch(rider, 'rider-22-local-4-None-20-754');
    await seeScreen(rider, 4);
  }

  /// A choice in a sheet, which may be longer than the phone.
  Future<void> choose(Phone phone, String text) async {
    final tile = find.ancestor(of: phone.containing(text), matching: find.byType(ListTile));
    for (var i = 0; i < 4 && tile.evaluate().isEmpty && phone.type(ListView).evaluate().isNotEmpty; i++) {
      await pump(const Duration(milliseconds: 400));
      if (tile.evaluate().isNotEmpty) break;
      await drag(phone.type(ListView).last, const Offset(0, -150));
      await pump(const Duration(milliseconds: 300));
    }
    await touchOn(phone, tile);
  }

  /// From the rider's home to a paid cash fare and the captain's rating. The captain is online, wherever the last trip left him.
  /// With [collect] false it stops when the trip has ended and the captain has not yet taken the cash,
  /// which is when the rider may still pay it another way.
  Future<void> cashTrip(Phone rider, Phone captain, {String? newName, bool collect = true}) async {
    await riderBooks(rider, newName: newName);
    await seeScreen(captain, 2);
    await touch(captain, 'captain-02-fig-19:2128');
    await seeScreen(captain, 3);
    await seeScreen(rider, 33);
    await drives(captain, Gps.tahrir);
    await touch(captain, 'captain-03-fig-19:2132');
    await seeScreen(captain, 4);
    await touch(captain, 'captain-04-fig-19:2134');
    await seeScreen(captain, 5);
    await seeScreen(rider, 34);
    await touch(rider, 'rider-34-fig-19:2084');
    await seeScreen(rider, 35);
    await until(() => startCode(rider) != null, 'the start code', on: rider);
    await write(captain, 'trip-start-input', startCode(rider)!);
    await touch(captain, 'captain-05-fig-19:2136');
    await seeScreen(captain, 6);
    await drives(captain, Gps.babYemen);
    await touch(captain, 'captain-06-fig-19:2138');
    await seeScreen(captain, 7);
    if (!collect) return;
    // The cash button answers once the trip's money has loaded.
    await until(() => captain.seen.any((e) => e.path.endsWith('/financial-summary') && e.status == 200), 'the fare', on: captain);
    await settled([captain]);
    await touch(captain, 'captain-07-fig-19:2140');
    await seeScreen(captain, 28);
    await touch(captain, 'rating-star-5');
    await touch(captain, 'captain-28-fig-19:2142');
    await seeScreen(captain, 1);
    await seeScreen(rider, 9);
  }

  /// Screens 23, 44 and 49: a role gains groups of rights.
  Future<void> ownerWidens(Phone control, String row, List<int> groups) async {
    await seeScreen(control, 23);
    await touch(control, row);
    await touch(control, 'staff-role-permissions');
    await seeScreen(control, 44);
    for (final group in groups) {
      await touch(control, 'control-44-group-$group');
    }
    await touch(control, 'control-44-fig-32:2972');
    await seeScreen(control, 49);
  }

  /// Screen 35, then screen 38 on the colleague's own phone: activation, a password and an authenticator.
  /// Returns what the colleague signs in with again: the email, the password and the authenticator key.
  Future<Staff> ownerAddsColleague(Phone control, Phone colleague, {required String name, required String role, String city = 'صنعاء'}) async {
    await seeScreen(control, 35);
    final email = 'desk${digits(6)}@live.test';
    await write(control, 'control-staff-name', name);
    await write(control, 'control-staff-email', email);
    for (final (key, choice) in [('control-35-role', role), ('control-35-city', city)]) {
      await touch(control, key);
      await touchOn(control, find.widgetWithText(ListTile, choice));
    }
    await touch(control, 'control-35-fig-32:2884');
    await see(control, control.key('staff-activation-code'));
    final code = widget<SelectableText>(control.type(SelectableText)).data!;
    await touchOn(control, control.text('تم'));
    await seeScreen(control, 49);

    const password = 'a long password for the desk';
    await write(colleague, 'admin-email', email);
    await write(colleague, 'admin-secret', code);
    await touch(colleague, 'control-38-fig-19:2412');
    await see(colleague, colleague.key('staff-password'));
    for (final key in ['staff-password', 'staff-password-again']) {
      await enterText(colleague.key(key), password);
    }
    await touch(colleague, 'staff-activate');
    await see(colleague, colleague.key('staff-activation-done'));
    final secret = widget<SelectableText>(colleague.type(SelectableText)).data!;
    await touch(colleague, 'staff-activation-done');
    await write(colleague, 'admin-secret', password);
    await touch(colleague, 'control-38-fig-19:2412');
    await see(colleague, colleague.text('رمز تطبيق المصادقة'));
    await write(colleague, 'admin-code', Live.totpNow(secret));
    await touch(colleague, 'control-38-fig-19:2412');
    await seeScreen(colleague, 1);
    return (email: email, password: password, secret: secret);
  }

  /// A colleague whose session ended signs in again on screen 38, with the next authenticator code.
  Future<void> staffSignsIn(Phone desk, Staff staff) async {
    await seeScreen(desk, 38);
    await write(desk, 'admin-email', staff.email);
    await write(desk, 'admin-secret', staff.password);
    await touch(desk, 'control-38-fig-19:2412');
    await see(desk, desk.text('رمز تطبيق المصادقة'));
    await write(desk, 'admin-code', Live.totpNow(staff.secret));
    await touch(desk, 'control-38-fig-19:2412');
    await seeScreen(desk, 1);
  }
}

typedef Staff = ({String email, String password, String secret});

/// The six digits the rider reads to the captain, and not a trip number.
String? startCode(Phone rider) =>
    RegExp(r'(?<!\d)\d{6}(?!\d)').firstMatch(rider.shown.replaceAll(RegExp(r'\d{6,}(?= \|)(?<=• \d+)'), ''))?.group(0);
