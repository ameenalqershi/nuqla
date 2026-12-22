import 'package:flutter/material.dart';
import 'screen_feature.dart';
import 'slot_text.dart';

/// The last feature of every app. A slot whose service is switched off says so;
/// it never shows the sample value of the design as if it were real.
final class SwitchedOffSlots extends ScreenFeature {
  const SwitchedOffSlots();

  static const _services = [
    'risk-',
    'epay-',
    'settle-',
    'expense-',
    'zone-',
    'fleet-',
    'demand-',
    'notice-',
    'promo-',
    'homeward-',
    'rules-',
    'privacy-',
    'safety-',
    'system-',
    'security-',
    'control-staff-',
    'control-role-',
    'control-rider-',
    'control-filter-',
    'captain-join-',
    'captain-vehicle-',
    'captain-document-',
    'performance-unavailable',
  ];

  @override
  Widget? value(String key, Text original) {
    if (key.startsWith('system-dot-')) {
      return Text(
        original.data ?? '',
        textDirection: original.textDirection,
        textAlign: original.textAlign,
        style: original.style?.copyWith(color: const Color(0xFF9AAAB5)),
      );
    }
    final text = _text(key, original.data ?? '');
    return text == null ? null : slotText(original, text);
  }

  static String? _text(String key, String sample) {
    // Only the first row of an empty list explains why it is empty.
    if (key.startsWith('support-')) return key.endsWith('-0') || !key.contains('-row-') ? 'غير متاح' : '';
    if (key.startsWith('control-audit-detail-')) return '—';
    if (key.startsWith('control-audit-')) return key == 'control-audit-title-0' ? 'سجل التدقيق غير متاح' : '';
    if (key == 'captain-join-submit' || key.startsWith('captain-document-title-')) return sample;
    // Recent searches are not kept yet: the first row says so, and the rest stay empty.
    if (key.startsWith('recent-')) return key == 'recent-0' ? 'لا عمليات بحث سابقة' : '';
    if (key == 'current-location') return 'اختر نقطة انطلاقك على الخريطة';
    // Street names drawn on the picture of a map are not facts.
    if (key == 'home-map') return '';
    if (key == 'unavailable') return '—';
    return _services.any(key.startsWith) ? 'غير متاح' : null;
  }
}
