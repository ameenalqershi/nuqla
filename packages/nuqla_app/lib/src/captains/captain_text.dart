import 'package:nuqla_api_client/nuqla_api_client.dart';
import '../shared/yemen_time.dart';

/// What a captain and their documents are called on every screen.
String captainName(Captain c) => c.fullName.trim().isEmpty ? 'كابتن دون اسم مسجل' : c.fullName;

String captainState(Captain c) => switch (c.status) {
  'pending' => 'بانتظار المراجعة',
  'suspended' => 'موقوف',
  'rejected' => 'مرفوض',
  _ => switch (c.availability) {
    'online' => 'متاح',
    'busy' => 'في رحلة',
    'break' => 'استراحة',
    _ => 'غير متصل',
  },
};

String captainRating(Captain c) => c.rating?.toStringAsFixed(1) ?? 'بدون تقييم';

String documentState(Document d) {
  final until = d.expiresAt == null ? '' : ' • حتى ${yemenDate(d.expiresAt!)}';
  return switch (d.status) {
    'approved' => 'معتمدة$until',
    'pending' => 'قيد المراجعة$until',
    'expired' => 'منتهية الصلاحية',
    _ => 'مرفوضة',
  };
}
