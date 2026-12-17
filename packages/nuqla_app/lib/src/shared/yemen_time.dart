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

/// Times are shown in Yemen time, which has no daylight saving.
String auditTime(DateTime value, {DateTime? now}) {
  const months = [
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
  final t = value.toUtc().add(const Duration(hours: 3)),
      today = (now ?? DateTime.now()).toUtc().add(const Duration(hours: 3));
  final clock = '${t.hour.toString().padLeft(2, '0')}:${t.minute.toString().padLeft(2, '0')}';
  if (t.year == today.year && t.month == today.month && t.day == today.day) return clock;
  return '${t.day} ${months[t.month - 1]}${t.year == today.year ? '' : ' ${t.year}'} • $clock';
}
