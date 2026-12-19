import 'package:flutter/material.dart';

/// Rows whose icon was exported as a dot, by app and screen, from the first row to the last.
const rowIcons = <String, List<IconData>>{
  'rider 31': [
    Icons.person_outline, // حسابي
    Icons.history, // رحلاتي
    Icons.account_balance_wallet_outlined, // المحفظة
    Icons.local_offer_outlined, // العروض
    Icons.place_outlined, // الأماكن المحفوظة
    Icons.settings_outlined, // الإعدادات
    Icons.support_agent, // الدعم
  ],
  'rider 41': [
    Icons.directions_car_outlined, // مشكلة في رحلة
    Icons.sos, // بلاغ طوارئ
    Icons.credit_card_off_outlined, // مشكلة في الدفع
    Icons.confirmation_number_outlined, // تذاكري
  ],
  'rider 56': [
    Icons.directions_car_outlined, // أجرة الرحلة
    Icons.hourglass_empty, // الانتظار
    Icons.volunteer_activism_outlined, // الإكرامية
    Icons.local_offer_outlined, // الخصم
    Icons.receipt_long_outlined, // الإجمالي المدفوع
  ],
  'rider 57': [
    Icons.directions_car_outlined, // حالة الرحلة
    Icons.link, // رابط المشاركة
    Icons.contact_phone_outlined, // جهة اتصال موثوقة
  ],
  // The inbox, the tickets, the ratings and the lists of people hold any content, so every row has the same icon.
  'rider 58': [Icons.notifications_none, Icons.notifications_none, Icons.notifications_none],
  'rider 59': [Icons.confirmation_number_outlined, Icons.confirmation_number_outlined],
  'rider 60': [
    Icons.tag, // رقم العملية
    Icons.payments_outlined, // المبلغ
    Icons.info_outline, // الحالة
    Icons.account_balance_outlined, // المزود
    Icons.event_outlined, // التاريخ
  ],
  'captain 30': [
    Icons.trip_origin, // نقطة الالتقاء
    Icons.place_outlined, // الوجهة
    Icons.route_outlined, // المسافة والمدة
    Icons.payments_outlined, // الأجرة
    Icons.percent, // العمولة
    Icons.trending_up, // صافي الأرباح
  ],
  'captain 32': [
    Icons.date_range_outlined, // الفترة
    Icons.payments_outlined, // إجمالي الأجرة
    Icons.percent, // العمولة
    Icons.money, // المبالغ المدفوعة نقداً
    Icons.account_balance_wallet_outlined, // صافي التسوية
    Icons.info_outline, // الحالة
  ],
  'captain 35': [
    Icons.info_outline, // الحالة
    Icons.subject, // الموضوع
    Icons.support_agent, // رد الدعم
    Icons.attach_file, // المرفقات
  ],
  'captain 48': [Icons.swap_vert, Icons.swap_vert, Icons.swap_vert, Icons.swap_vert],
  'captain 49': [
    Icons.receipt_outlined, // an expense
    Icons.receipt_outlined, // an expense
    Icons.functions, // إجمالي المصروفات
    Icons.trending_up, // صافي الأرباح
  ],
  'captain 50': [Icons.star_outline, Icons.star_outline, Icons.star_outline],
  'captain 51': [Icons.account_balance_outlined, Icons.account_balance_outlined, Icons.account_balance_outlined],
  'captain 52': [
    Icons.social_distance, // المسافة بعيدة
    Icons.event_busy_outlined, // غير متاح حالياً
    Icons.more_horiz, // سبب آخر
  ],
  'control 40': [
    Icons.published_with_changes, // إعادة تعيين الكابتن
    Icons.phone_outlined, // الاتصال بالطرفين
    Icons.cancel_outlined, // إلغاء الرحلة
    Icons.history, // سجل الأحداث
  ],
  'control 41': [
    Icons.info_outline, // الحالة
    Icons.person_outline, // العميل
    Icons.directions_car_outlined, // الرحلة
    Icons.subject, // الموضوع
    Icons.support_agent, // المسؤول
    Icons.notes, // الملاحظات
  ],
  'control 42': [
    Icons.warning_amber, // نوع التنبيه
    Icons.payments_outlined, // المبلغ
    Icons.person_outline, // الحساب
    Icons.fact_check_outlined, // الدليل
    Icons.info_outline, // الحالة
  ],
  'control 43': [
    Icons.account_balance_outlined, // مزود الدفع
    Icons.tag, // مرجع داخلي
    Icons.link, // مرجع المزود
    Icons.payments_outlined, // المبلغ الداخلي
    Icons.price_check, // المبلغ لدى المزود
    Icons.info_outline, // الحالة
  ],
  'control 44': [
    Icons.directions_car_outlined, // عرض الرحلات
    Icons.published_with_changes, // إعادة تعيين الكابتن
    Icons.sell_outlined, // تعديل التسعير
    Icons.price_check, // اعتماد التسويات
    Icons.bar_chart, // عرض التقارير
    Icons.manage_accounts_outlined, // إدارة المستخدمين
  ],
  'control 45': [
    Icons.check_circle_outline, // مكتملة
    Icons.cancel_outlined, // ملغاة
    Icons.schedule, // متوسط وقت الوصول
    Icons.payments_outlined, // متوسط الأجرة
    Icons.location_city, // المدينة الأعلى طلباً
  ],
  'control 46': [
    Icons.trending_up, // صافي عمولة المنصة
    Icons.account_balance_wallet_outlined, // مستحقات الكباتن
    Icons.credit_card, // مدفوعات إلكترونية
    Icons.money, // مدفوعات نقدية
    Icons.undo, // الاستردادات
  ],
  'control 47': [
    Icons.event_available_outlined, // خدمة الحجز
    Icons.place_outlined, // خدمة المواقع
    Icons.credit_card, // الدفع الإلكتروني
    Icons.notifications_none, // الإشعارات
    Icons.queue_outlined, // طابور العمليات
    Icons.warning_amber, // آخر حادث
  ],
  'control 67': [Icons.person_outline, Icons.person_outline, Icons.person_outline, Icons.person_outline],
  'control 68': [Icons.person_outline, Icons.person_outline, Icons.person_outline],
  'control 69': [Icons.schedule, Icons.schedule, Icons.schedule, Icons.schedule, Icons.schedule],
  'control 70': [
    Icons.payments_outlined, // إجمالي الأجرة
    Icons.percent, // عمولة المنصة
    Icons.money, // مدفوعات نقدية
    Icons.price_check, // التسوية المطلوبة
  ],
  'control 71': [
    Icons.groups_outlined, // الكباتن النشطون
    Icons.check_circle_outline, // متوسط القبول
    Icons.cancel_outlined, // متوسط الإلغاء
    Icons.star_outline, // متوسط التقييم
    Icons.schedule, // متوسط ساعات العمل
  ],
  'control 72': [
    Icons.groups_outlined, // العملاء النشطون
    Icons.person_add_alt, // عملاء جدد
    Icons.favorite_border, // الاحتفاظ
    Icons.directions_car_outlined, // متوسط الرحلات
    Icons.feedback_outlined, // الشكاوى
  ],
  'control 73': [
    Icons.check_circle_outline, // العمليات الناجحة
    Icons.hourglass_empty, // المعلقة
    Icons.error_outline, // الفاشلة
    Icons.undo, // المبالغ المستردة
    Icons.difference_outlined, // فروقات المطابقة
  ],
  'control 74': [
    Icons.account_balance_outlined, // المزود
    Icons.info_outline, // حالة الخدمة
    Icons.tune, // وضع التشغيل
    Icons.sync, // آخر مطابقة
    Icons.show_chart, // معدل النجاح
  ],
  'control 75': [
    Icons.bolt_outlined, // الإجراء
    Icons.person_outline, // المستخدم
    Icons.history, // القيمة السابقة
    Icons.edit_outlined, // القيمة الجديدة
    Icons.schedule, // الوقت
  ],
};
