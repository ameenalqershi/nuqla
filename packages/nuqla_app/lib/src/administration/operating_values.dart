import 'dart:convert';
import 'dart:math';
import 'package:flutter/widgets.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/arabic_count.dart';
import '../shared/change_confirmation.dart';
import '../shared/money_text.dart';
import '../shared/choice_sheet.dart';

/// The groups control 25 opens, each with its values in order. A value the server does not list
/// belongs to a feature that is switched off, so it is not shown.
const settingGroups = {
  'money': ('المكافآت والعروض', ['invitation.reward', 'invitation.join_days', 'invitation.reward_days', 'promotion.uses_per_rider', 'captain.weekly_goal', 'captain.levels']),
  'trip': ('الرحلة والانتظار', ['trip.quote_seconds', 'trip.arrival_meters', 'trip.no_show_seconds', 'trip.start_code_seconds', 'trip.reassignments']),
  'demand': ('الطلب والتوقعات', ['demand.levels', 'demand.trips_per_captain']),
  'safety': ('الأمان', ['safety.share_seconds', 'safety.deviation_meters']),
  'payments': ('المدفوعات وجهات السداد', ['payment.limits', 'collection.transfer', 'collection.wallet', 'collection.office']),
  'risk': ('كشف العمليات المشبوهة', ['risk.failed_top_ups', 'risk.duplicate_minutes', 'risk.quick_transfer_minutes', 'risk.quick_transfer_percent', 'risk.minimum_amount', 'risk.withdrawal_multiple', 'risk.pair_trips']),
  'service': ('بيانات الخدمة والمدن', ['support.phone', 'service.cities', 'app.android_url', 'app.apple_url']),
};

typedef _Number = ({String name, String unit, int low, int high, int scale, bool second});
const _numbers = <String, _Number>{
  'invitation.join_days': (name: 'مهلة إدخال رمز الدعوة بعد التسجيل', unit: 'يوم', low: 1, high: 90, scale: 1, second: true),
  'invitation.reward_days': (name: 'صلاحية مكافأة الدعوة', unit: 'يوم', low: 1, high: 365, scale: 1, second: true),
  'promotion.uses_per_rider': (name: 'استخدامات الراكب للعرض الواحد', unit: 'مرة', low: 1, high: 100, scale: 1, second: true),
  'trip.quote_seconds': (name: 'مدة ثبات الأجرة قبل الطلب', unit: 'دقيقة', low: 1, high: 15, scale: 60, second: false),
  'trip.arrival_meters': (name: 'أبعد مسافة لتأكيد الوصول', unit: 'متر', low: 50, high: 500, scale: 1, second: false),
  'trip.no_show_seconds': (name: 'انتظار الكابتن قبل «لم يحضر الراكب»', unit: 'دقيقة', low: 2, high: 30, scale: 60, second: false),
  'trip.start_code_seconds': (name: 'صلاحية رمز بدء الرحلة', unit: 'دقيقة', low: 1, high: 15, scale: 60, second: false),
  'trip.reassignments': (name: 'أقصى مرات لتغيير كابتن الرحلة', unit: 'مرة', low: 1, high: 5, scale: 1, second: false),
  'safety.share_seconds': (name: 'مدة عمل رابط مشاركة الرحلة', unit: 'ساعة', low: 1, high: 24, scale: 3600, second: false),
  'safety.deviation_meters': (name: 'الابتعاد عن المسار قبل التنبيه', unit: 'متر', low: 200, high: 20000, scale: 1, second: false),
  'risk.failed_top_ups': (name: 'محاولات شحن فاشلة في ساعة', unit: 'محاولة', low: 2, high: 100, scale: 1, second: true),
  'risk.duplicate_minutes': (name: 'المدة بين دفعتين متطابقتين', unit: 'دقيقة', low: 1, high: 60, scale: 1, second: true),
  'risk.quick_transfer_minutes': (name: 'تحويل المبلغ بعد شحنه خلال', unit: 'دقيقة', low: 1, high: 1440, scale: 1, second: true),
  'risk.quick_transfer_percent': (name: 'نسبة المبلغ المحوّل بعد شحنه', unit: '%', low: 10, high: 100, scale: 1, second: true),
  'risk.minimum_amount': (name: 'أصغر مبلغ يُفحص', unit: 'ر.ي', low: 0, high: 10000000, scale: 100, second: true),
  'risk.withdrawal_multiple': (name: 'سحب أكبر من معتاد الكابتن بمقدار', unit: 'ضعف', low: 2, high: 100, scale: 1, second: true),
  'risk.pair_trips': (name: 'رحلات الراكب مع الكابتن نفسه في اليوم', unit: 'رحلة', low: 2, high: 50, scale: 1, second: true),
};
final Map<String, String> operatingNames = {
  for (final e in _numbers.entries) e.key: e.value.name,
  'payment.limits': 'حدود الشحن والسحب', 'captain.levels': 'مستويات الكباتن', 'service.cities': 'المدن',
  'app.android_url': 'رابط التطبيق على Google Play', 'app.apple_url': 'رابط التطبيق على App Store',
};
const _tiers = ['الفضي', 'الذهبي', 'البلاتيني'];
const _hosts = {'app.android_url': 'play.google.com', 'app.apple_url': 'apps.apple.com'};

bool needsSecondPerson(String key) => key == 'payment.limits' || (_numbers[key]?.second ?? false);

String? operatingNote(String key) => switch (key) {
  'promotion.uses_per_rider' => 'يطبق على العروض الجديدة. العروض الحالية تبقى على عددها.',
  'captain.levels' => 'المستوى تقدير للكابتن، ولا يغيّر عمولته.',
  'service.cities' => 'إيقاف المدينة يمنع تسجيل كباتن جدد فيها. لإيقاف الطلبات عطّل مناطقها أولًا.',
  'trip.arrival_meters' || 'trip.no_show_seconds' || 'trip.reassignments' => 'الرحلات المنتهية تحتفظ بالقاعدة التي سُجلت بها.',
  _ => null,
};

String _shown(num value) => '$value'.replaceFirst(RegExp(r'\.0$'), '');
String operatingText(String key, String value) {
  final list = value.split(':').map(int.tryParse).toList();
  if (_numbers[key] case final n? when list.first != null) {
    final whole = list.first! % n.scale == 0;
    return whole ? countedText(list.first! ~/ n.scale, n.unit) : '${_shown(list.first! / n.scale)} ${n.unit}';
  }
  try {
    switch (key) {
      case 'payment.limits': return 'من ${list[0]! ~/ 100} إلى ${list[1]! ~/ 100} ر.ي';
      case 'captain.levels': return [for (var i = 0; i < 3; i++) '${_tiers[i]}: ${countedText(list[i * 2]!, 'رحلة')} وتقييم ${_shown(list[i * 2 + 1]! / 100)}'].join(' • ');
      case 'service.cities': return [for (final c in _cities(value)) c.enabled ? c.name : '${c.name} (موقوفة)'].join('، ');
      case 'app.android_url' || 'app.apple_url': return value.isEmpty ? 'غير مضاف' : '⁦$value⁩';
    }
  } catch (_) { /* An unknown form is shown as it is. */ }
  return value;
}

List<City> _cities(String value) => [for (final c in jsonDecode(value) as List) City.fromJson(c as Map<String, dynamic>)];
String _latin(String typed) => typed.replaceAllMapped(RegExp('[٠-٩]'), (m) => '${m[0]!.codeUnitAt(0) - 0x660}').replaceAll('٫', '.').trim();
int? _whole(String typed) => RegExp(r'^[0-9]{1,8}$').hasMatch(_latin(typed)) ? int.parse(_latin(typed)) : null;

String _newId() {
  final random = Random.secure(), b = List.generate(16, (_) => random.nextInt(256));
  b[6] = b[6] & 0x0f | 0x40; b[8] = b[8] & 0x3f | 0x80;
  final hex = b.map((x) => x.toRadixString(16).padLeft(2, '0')).join();
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-${hex.substring(12, 16)}-${hex.substring(16, 20)}-${hex.substring(20)}';
}

/// Asks for the new value. Null when nothing is to be sent; the reason was already shown.
Future<String?> askOperatingValue(BuildContext c, Setting s, void Function(String) say, bool Function() gone) async {
  Future<String?> ask(String title, String initial) async { final t = await askForValue(c, title, initial, length: 16); return t == null || gone() ? null : t; }
  String? refuse(String text) { say(text); return null; }
  final now = s.value.split(':').map(int.tryParse).toList();
  if (_numbers[s.key] case final n?) {
    final typed = await ask('${n.name} (${n.unit})', now.first == null ? '' : _shown(now.first! / n.scale));
    if (typed == null) return null;
    final value = _whole(typed);
    return value == null || value < n.low || value > n.high ? refuse('اكتب عددًا من ${n.low} إلى ${n.high}') : '${value * n.scale}';
  }
  switch (s.key) {
    case 'payment.limits':
      final low = await ask('أقل مبلغ بالريال', '${(now[0] ?? 0) ~/ 100}');
      if (low == null) return null;
      final high = await ask('أعلى مبلغ بالريال', '${(now.length > 1 ? now[1] ?? 0 : 0) ~/ 100}');
      if (high == null) return null;
      final (a, b) = (readRials(low)?.minorUnits, readRials(high)?.minorUnits);
      return a == null || b == null || b <= a || b > 1000000000 ? refuse('يجب أن يكون الأعلى أكبر من الأقل، وحتى 10000000 ريال') : '$a:$b';
    case 'captain.levels':
      final next = <int>[];
      for (var i = 0; i < 3; i++) {
        final trips = await ask('المستوى ${_tiers[i]}: رحلات آخر 30 يومًا', now.length == 6 ? '${now[i * 2]}' : '');
        if (trips == null) return null;
        final rating = await ask('المستوى ${_tiers[i]}: أقل تقييم (1 إلى 5)', now.length == 6 ? _shown(now[i * 2 + 1]! / 100) : '');
        if (rating == null) return null;
        final (count, stars) = (_whole(trips), double.tryParse(_latin(rating)));
        if (count == null || count < 1 || count > 3000 || stars == null || !(stars >= 1 && stars <= 5)) return refuse('اكتب عدد رحلات حتى 3000 وتقييمًا من 1 إلى 5');
        final score = (stars * 100).round();
        if (i > 0 && (count <= next[i * 2 - 2] || score < next[i * 2 - 1])) return refuse('يجب أن يكون كل مستوى أعلى من الذي قبله');
        next.addAll([count, score]);
      }
      return next.join(':');
    case 'app.android_url' || 'app.apple_url':
      final typed = await askForText(c, operatingNames[s.key]!, 'https://${_hosts[s.key]}/', action: 'متابعة', length: 300, initial: s.value);
      if (typed == null || gone()) return null;
      final uri = Uri.tryParse(typed.trim());
      return typed.trim().isEmpty ? '' : uri == null || uri.scheme != 'https' || uri.host != _hosts[s.key] || uri.path.length < 2 ? refuse('يبدأ الرابط بـ https://${_hosts[s.key]}/') : typed.trim();
    case 'service.cities':
      final cities = _cities(s.value);
      final city = await chooseFrom<City>(c, 'المدن', [(const City(id: '', name: '', enabled: true), 'إضافة مدينة'), for (final x in cities) (x, x.enabled ? x.name : '${x.name} • موقوفة')]);
      if (city == null || gone()) return null;
      final what = city.id.isEmpty ? 'name' : await chooseFrom(c, city.name, [('name', 'تعديل الاسم'), ('switch', city.enabled ? 'إيقاف' : 'تشغيل')]);
      if (what == null || gone()) return null;
      var changed = City(id: city.id, name: city.name, enabled: !city.enabled);
      if (what == 'name') {
        final typed = await askForText(c, city.id.isEmpty ? 'اسم المدينة الجديدة' : 'اسم المدينة', '', action: 'متابعة', length: 100, initial: city.name);
        if (typed == null || gone()) return null;
        final name = typed.trim();
        if (name.length < 2 || cities.any((x) => x.id != city.id && x.name == name)) return refuse('اكتب اسمًا غير مستخدم');
        changed = City(id: city.id.isEmpty ? _newId() : city.id, name: name, enabled: city.enabled);
      }
      final next = [for (final x in cities) x.id == changed.id ? changed : x, if (city.id.isEmpty) changed];
      return next.any((x) => x.enabled) ? jsonEncode([for (final x in next) x.toJson()]) : refuse('يجب أن تبقى مدينة واحدة على الأقل تعمل');
  }
  return refuse('حدّث التطبيق لتعديل هذه القيمة');
}
