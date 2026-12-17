import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'application/zone_desk.dart';

/// Every value a zone proposal changes, in the words staff approve.
List<String> zoneChanges(ZoneInput? before, ZoneInput after, {required String? Function(String id) cityName}) => [
  if (before == null) ...[
    'الاسم: ${after.name}',
    'المدينة: ${cityName(after.cityId) ?? 'غير معروفة'}',
    after.enabled ? 'تُفعَّل فور الاعتماد' : 'تبقى متوقفة بعد الاعتماد',
    'الحدود: ${boundarySize(after.polygon)}',
    'تبدأ بنسخة من أسعار المدينة الحالية',
  ] else ...[
    if (before.name != after.name) 'الاسم: من ${before.name} إلى ${after.name}',
    if (before.cityId != after.cityId)
      'المدينة: من ${cityName(before.cityId) ?? 'غير معروفة'} إلى ${cityName(after.cityId) ?? 'غير معروفة'}',
    if (before.enabled != after.enabled) after.enabled ? 'تفعيل المنطقة' : 'إيقاف المنطقة عن الحجوزات الجديدة',
    if (!_same(before.polygon, after.polygon))
      'الحدود: من ${boundarySize(before.polygon)} إلى ${boundarySize(after.polygon)}',
  ],
];

/// How large a boundary is.
String boundarySize(List<GeoPoint> p) =>
    '${p.length} ${p.length > 10 ? 'نقطة' : 'نقاط'} (${squareKilometers(p).toStringAsFixed(1)} كم²)';
bool _same(List<GeoPoint> a, List<GeoPoint> b) =>
    a.length == b.length &&
    Iterable<int>.generate(a.length).every((i) => a[i].latitude == b[i].latitude && a[i].longitude == b[i].longitude);
