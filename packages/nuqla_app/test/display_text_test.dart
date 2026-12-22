import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_app/src/shared/money_text.dart';
import 'package:nuqla_app/src/shell/switched_off_slots.dart';
import 'package:nuqla_app/src/trips/trip_text.dart';

/// How amounts, trip references and empty lists read on the original screens.
void main() {
  Money yer(int minor) => Money(minorUnits: minor, currency: 'YER');

  test('amounts group thousands and show fils only when there are any', () {
    expect(moneyText(yer(0)), '0 ر.ي');
    expect(moneyText(yer(68000)), '680 ر.ي');
    expect(moneyText(yer(1703689)), '17,036.89 ر.ي');
    expect(moneyText(yer(123456789050)), '1,234,567,890.50 ر.ي');
    expect(moneyText(yer(-150005)), '\u200e-1,500.05 ر.ي');
    expect(moneyText(const Money(minorUnits: 100, currency: 'USD')), '—');
    expect(groupedDigits(999), '999');
    expect(groupedDigits(1000), '1,000');
  });

  test('a trip reference shows its first eight digits, and other forms are kept', () {
    expect(tripReference('NU-2a1e7ac208e64b6ab7c1e0f2d3c4b5a6'), 'NU-2A1E7AC2');
    expect(tripReference('NU-ACTUAL'), 'NU-ACTUAL');
    expect(tripReference('NU-2a1e7ac2'), 'NU-2a1e7ac2');
  });

  test('recent searches, which are not kept yet, say so once instead of showing dashes', () {
    const slots = SwitchedOffSlots();
    String? shown(String key) => (slots.value(key, const Text('مديرية السبعين')) as Text?)?.data;

    expect(shown('recent-0'), 'لا عمليات بحث سابقة');
    expect(shown('recent-address-0'), '');
    expect(shown('recent-1'), '');
    expect(shown('recent-address-1'), '');
  });
}
