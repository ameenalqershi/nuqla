import 'package:nuqla_app/src/shared/app_clock.dart';

/// The same instant on a clock in Yemen, which is always three hours ahead of UTC.
DateTime yemenTime(DateTime instant) => instant.toUtc().add(const Duration(hours: 3));

const yemenMonths = [
  'يناير',
  'فبراير',
  'مارس',
  'أبريل',
  'مايو',
  'يونيو',
  'يوليو',
  'أغسطس',
  'سبتمبر',
  'أكتوبر',
  'نوفمبر',
  'ديسمبر',
];

/// Hours and minutes in Yemen.
String yemenClock(DateTime instant) {
  final at = yemenTime(instant);
  return '${at.hour.toString().padLeft(2, '0')}:${at.minute.toString().padLeft(2, '0')}';
}

/// The date in Yemen as year, month and day.
String yemenDate(DateTime instant) => dateText(yemenTime(instant));

/// A calendar date that already belongs to the reader.
String dateText(DateTime date) =>
    '${date.year}/${date.month.toString().padLeft(2, '0')}/${date.day.toString().padLeft(2, '0')}';

/// The day and month of an instant in Yemen, with the year when it is not this one.
String yemenDay(DateTime instant, {DateTime? now}) {
  final t = yemenTime(instant), year = yemenTime(now ?? appClock.now()).year;
  return '${t.day} ${yemenMonths[t.month - 1]}${t.year == year ? '' : ' ${t.year}'}';
}

/// Times are shown in Yemen time, which has no daylight saving.
String auditTime(DateTime value, {DateTime? now}) {
  final t = value.toUtc().add(const Duration(hours: 3)),
      today = (now ?? appClock.now()).toUtc().add(const Duration(hours: 3));
  final time = '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}';
  if (t.year == today.year && t.month == today.month && t.day == today.day) return time;
  return '${t.day} ${yemenMonths[t.month - 1]}${t.year == today.year ? '' : ' ${t.year}'} • $time';
}
