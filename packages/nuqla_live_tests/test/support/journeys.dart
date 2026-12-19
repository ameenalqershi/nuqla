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
    await write(control, 'admin-secret', await Live.server.adminCode());
    await touch(control, 'control-38-fig-19:2412');
    await seeScreen(control, 1);
  }

  /// Chooses a photo, and accepts the expiry date the calendar offers.
  Future<void> _photo(Phone captain, String button) async {
    await touch(captain, button);
    await touch(captain, 'document-image-gallery');
  }

  Future<void> _accept(Phone captain) async {
    await see(captain, captain.type(DatePickerDialog));
    final ok = captain.text('OK');
    await touchOn(captain, ok.evaluate().isEmpty ? captain.text('حسنًا') : ok);
    await until(() => captain.type(DatePickerDialog).evaluate().isEmpty, 'the calendar to close', on: captain);
  }

  /// Screens 23, 24, 25, 16 and 34: name, identity, vehicle and its papers.
  Future<String> captainJoins(Phone captain, {required String name}) async {
    final phone = await captainSignsIn(captain);
    await see(captain, captain.text('+967$phone'));
    await write(captain, 'captain-join-name', name);
    await touch(captain, 'captain-23-fig-19:2190');
    await seeScreen(captain, 24);
    await write(captain, 'captain-join-number', digits(11));
    for (final (i, button) in ['captain-24-identity', 'captain-24-license'].indexed) {
      await _photo(captain, button);
      await _accept(captain);
      await until(() => captain.containing('تم الاختيار').evaluate().length == i + 1, 'the photo', on: captain);
    }
    await touch(captain, 'captain-24-fig-19:2192');
    await seeScreen(captain, 25, within: const Duration(seconds: 60));
    for (final MapEntry(:key, :value) in {'make': 'هيونداي', 'model': 'أكسنت', 'plate': digits(6), 'year': '2021'}.entries) {
      await write(captain, 'captain-vehicle-$key', value);
    }
    await touch(captain, 'captain-25-fig-32:2716');
    await touchOn(captain, captain.text('اقتصادي'));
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
      await _accept(captain);
      await _photo(captain, 'captain-34-image');
      await see(captain, captain.text('تم اختيار الصورة'));
      await touch(captain, 'captain-34-fig-19:2200');
      await seeScreen(captain, 16, within: const Duration(seconds: 60));
    }
    return phone;
  }

  /// Screens 26, 6, 68 and 8: every file is opened, then papers, vehicle and captain are approved.
  Future<void> ownerApproves(Phone control, String name) async {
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
    await touch(control, 'control-08-fig-32:2828');
    await seeScreen(control, 49, within: const Duration(seconds: 40));
  }

  Future<void> captainGoesOnline(Phone captain) async {
    await touch(captain, 'captain-53-fig-32:2676');
    await seeScreen(captain, 21);
    await see(captain, captain.text('الحالة مؤكدة من الخادم'));
    await touch(captain, 'captain-21-fig-19:2120');
    await seeScreen(captain, 1);
    await see(captain, captain.text('أنت متصل'));
  }

  /// Screens 2, 29, 20, 4 and 22: from where the phone stands, in cash.
  Future<void> riderBooks(Phone rider, {String to = 'باب اليمن', String? newName}) async {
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
    await touch(rider, 'rider-04-fig-19:2058');
    await seeScreen(rider, 22);
    await touch(rider, 'rider-22-local-4-None-20-754');
    await seeScreen(rider, 4);
    await touch(rider, 'rider-04-fig-19:2058');
    if (newName != null) {
      // A new rider has no name yet: the app asks for it here, and then books.
      await see(rider, rider.text('ما اسمك؟'));
      await enterText(rider.key('change-value'), newName);
      await touch(rider, 'change-next');
    }
    await seeScreen(rider, 32);
  }
}
