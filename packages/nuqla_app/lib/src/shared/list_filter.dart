import 'package:nuqla_api_client/nuqla_api_client.dart';

const tripStates = {
  'searching': 'قيد البحث',
  'assigned': 'مُسندة',
  'arriving': 'الكابتن في الطريق',
  'arrived': 'وصل الكابتن',
  'inProgress': 'جارية',
  'completed': 'مكتملة',
  'cancelled': 'ملغاة',
  'noShow': 'عدم حضور',
};
const captainStates = {
  'online': 'متاح',
  'busy': 'في رحلة',
  'break': 'استراحة',
  'offline': 'غير متصل',
  'approved': 'معتمد',
  'pending': 'بانتظار المراجعة',
  'suspended': 'موقوف',
};
const riderStates = {'active': 'نشط', 'suspended': 'موقوف'};
const documentStates = {
  'approved': 'وثائق معتمدة',
  'pending': 'وثائق قيد المراجعة',
  'expired': 'وثائق منتهية',
  'rejected': 'وثائق مرفوضة',
};
const tripPeriods = {1: 'اليوم', 7: 'آخر 7 أيام', 30: 'آخر 30 يومًا', 90: 'آخر 90 يومًا'};

String riderName(RiderAdminSummary r) => r.profile.fullName.trim().isEmpty ? 'عميل دون اسم' : r.profile.fullName;

/// What staff chose on the original filter screens 62 and 65. Absent means all.
final class ListFilter {
  ListFilter({this.city, this.status, this.days, this.category, this.documents, this.query, this.rider});
  City? city;
  String? status, documents, query;
  int? days;
  VehicleCategory? category;

  /// The trips or tickets of one customer, opened from their page.
  final RiderAdminSummary? rider;

  ListFilter copy() => ListFilter(
    city: city,
    status: status,
    days: days,
    category: category,
    documents: documents,
    query: query,
    rider: rider,
  );

  /// Whole days start at midnight in Yemen, which is always three hours ahead of UTC.
  DateTime? since(DateTime now) {
    if (days == null) return null;
    final local = now.toUtc().add(const Duration(hours: 3));
    return DateTime.utc(local.year, local.month, local.day).subtract(Duration(hours: 3, days: days! - 1));
  }

  String summary(Map<String, String> states, String none) {
    final parts = [
      ?rider?.profile.fullName,
      ?city?.name,
      ?states[status],
      ?category?.name,
      ?documentStates[documents],
      ?tripPeriods[days],
      ?query,
    ];
    return parts.isEmpty ? none : parts.join(' • ');
  }
}
