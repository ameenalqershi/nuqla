using System.Globalization;
using System.Text;
using Npgsql;

namespace Demo;

/// <summary>Proves that the demo holds every scenario: a row is counted for each, and a full demo without one of them fails.</summary>
internal static class DemoCoverage
{
    private static readonly (string Group, string Name, string From, int Least)[] All =
    [
        .. Each("الرحلات", "trips.trips", "\"Status\"", 1, ("مكتملة", "Completed"), ("ملغاة", "Cancelled"), ("لم يحضر الراكب", "NoShow"), ("جارية الآن", "InProgress")),
        ("الرحلات", "في الطريق إلى الراكب أو عنده", "trips.trips WHERE \"Status\" IN ('Assigned','Arriving','Arrived')", 1),
        ("الرحلات", "ألغاها الراكب", "trips.cancellation_quotes q JOIN trips.trips t ON t.\"Id\"=q.\"TripId\" WHERE q.\"ActorRole\"='rider' AND t.\"Status\"='Cancelled'", 1),
        ("الرحلات", "ألغاها الكابتن", "trips.cancellation_quotes q JOIN trips.trips t ON t.\"Id\"=q.\"TripId\" WHERE q.\"ActorRole\"='captain' AND t.\"Status\"='Cancelled'", 1),
        ("الرحلات", "نُقلت إلى كابتن آخر", "trips.assignment_releases", 1),
        ("الرحلات", "عداد المسافة", "trips.trip_meters", 100),
        ("الرحلات", "تقييم من الراكب", "trips.participant_ratings WHERE \"ActorRole\"='rider'", 100),
        ("الرحلات", "تقييم من الكابتن", "trips.participant_ratings WHERE \"ActorRole\"='captain'", 100),
        ("الرحلات", "تقييم سيئ", "trips.participant_ratings WHERE \"Score\"<=2", 1),
        ("الرحلات", "مشاركة الرحلة", "safety.trip_share_grants", 1),
        ("الرحلات", "اكتملت ولم يُؤكد نقدها", "trips.trips t WHERE t.\"Status\"='Completed' AND NOT EXISTS (SELECT 1 FROM finance.cash_settlement_lines l WHERE l.\"TripId\"=t.\"Id\") AND NOT EXISTS (SELECT 1 FROM payments.operations p WHERE p.\"TripId\"=t.\"Id\" AND p.\"Status\"='Succeeded')", 1),
        .. Each("العروض", "dispatch.offers", "\"State\"", 1, ("قبلها الكابتن", "Accepted"), ("رفضها", "Rejected"), ("انتهى وقتها", "Expired"), ("سبقه إليها غيره", "Superseded")),
        .. Each("الكباتن", "fleet.captain_duty", "\"State\"", 1, ("متصل الآن", "Online"), ("مشغول الآن", "Busy"), ("غير متصل", "Offline")),
        ("الكباتن", "استراحة", "fleet.duty_observations WHERE \"State\"='Break'", 1),
        .. Each("الكباتن", "captain_onboarding.document_reviews", "\"State\"", 1, ("وثيقة معتمدة", "Approved"), ("وثيقة مرفوضة", "Rejected"), ("وثيقة تنتظر", "Pending")),
        .. Each("الكباتن", "fleet.vehicles", "\"Approval\"", 1, ("مركبة معتمدة", "Approved"), ("مركبة تنتظر", "Pending"), ("مركبة مرفوضة", "Rejected")),
        ("الكباتن", "وثيقة تنتهي خلال أسبوعين", "captain_onboarding.document_reviews WHERE \"State\"='Approved' AND \"ExpiresAt\"<now()+interval '14 days'", 1),
        ("الكباتن", "مصروفات", "finance.captain_expenses", 20),
        .. Each("الحسابات", "identity.accounts", "\"Status\"", 1, ("نشط", "active"), ("موقوف", "suspended")),
        ("الحسابات", "إيقاف حتى موعد", "identity.account_suspensions WHERE \"Until\" IS NOT NULL", 1),
        ("الحسابات", "طلب حذف الحساب", "identity.account_deletions", 1),
        ("الحسابات", "غيّر رقم هاتفه", "identity.accounts WHERE \"Phone\" LIKE '+9677040%'", 1),
        ("الحسابات", "أماكن محفوظة", "customers.saved_locations", 20),
        .. Each("المحفظة", "payments.top_ups", "\"Status\"", 1, ("شحن ناجح", "Succeeded"), ("شحن فاشل", "Failed"), ("شحن ينتظر المزود", "Pending")),
        .. Each("المحفظة", "wallet.postings", "\"Kind\"", 1, ("قيد شحن", "Funding"), ("قيد تحويل", "Transfer"), ("قيد دفع", "Payment"), ("قيد أرباح", "Earning"), ("حجز لسحب", "Hold"), ("فك حجز", "Release"), ("صرف", "Payout"), ("استرداد", "Refund")),
        .. Each("المدفوعات", "payments.operations", "\"Kind\"", 1, ("أجرة إلكترونية", "Fare"), ("إكرامية", "Tip"), ("رد مبلغ", "Refund")),
        .. Each("المدفوعات", "payments.payouts", "\"Status\"", 1, ("سحب منفذ", "Succeeded"), ("سحب ينتظر", "Pending"), ("سحب مرفوض", "Rejected"), ("سحب فشل لدى المزود", "Failed")),
        .. Each("المدفوعات", "payments.refund_requests", "\"Status\"", 1, ("استرداد منفذ", "Succeeded"), ("استرداد ينتظر الشخص الثاني", "Pending"), ("استرداد مرفوض", "Rejected")),
        ("المدفوعات", "مطابقة معتمدة", "payments.provider_records WHERE \"ApprovedAt\" IS NOT NULL", 1),
        ("المدفوعات", "مطابقة تنتظر", "payments.provider_records WHERE \"ApprovedAt\" IS NULL", 1),
        ("المدفوعات", "مزود موقوف", "payments.provider_switches WHERE NOT \"Enabled\"", 1),
        ("التسويات", "كشوف أسبوعية", "finance.cash_settlement_drafts", 10),
        ("التسويات", "معتمدة", "finance.cash_settlement_approval_decisions WHERE \"Approved\"", 1),
        ("التسويات", "مرفوضة", "finance.cash_settlement_approval_decisions WHERE NOT \"Approved\"", 1),
        ("التسويات", "تنتظر الشخص الثاني", "finance.cash_settlement_approvals a WHERE NOT EXISTS (SELECT 1 FROM finance.cash_settlement_approval_decisions d WHERE d.\"ApprovalId\"=a.\"Id\")", 1),
        ("التسويات", "عمولة محصلة", "finance.cash_remittances", 1),
        ("العروض والدعوات", "قسائم", "promotions.catalog", 6),
        ("العروض والدعوات", "قسائم مستخدمة", "promotions.redemptions", 5),
        ("العروض والدعوات", "دعوات أصدقاء", "promotions.referral_attributions", 1),
        ("العروض والدعوات", "مكافأة دعوة مصروفة", "promotions.catalog WHERE \"OwnerId\" IS NOT NULL", 1),
        ("العروض والدعوات", "كابتن بلغ هدف الأسبوع", "finance.cash_settlement_drafts WHERE \"BonusMinor\">0", 1),
        .. Each("الدعم", "support.tickets", "\"Status\"", 1, ("تذكرة مفتوحة", "Open"), ("قيد المعالجة", "InProgress"), ("مغلقة", "Closed")),
        ("الدعم", "مرفقات", "support.ticket_attachments WHERE \"TicketId\" IS NOT NULL", 1),
        ("الدعم", "إشعارات", "support.notices", 500),
        ("الدعم", "إشعارات مقروءة", "support.notices WHERE \"ReadAt\" IS NOT NULL", 1),
        ("الدعم", "إشعار جماعي", "support.notice_drafts WHERE \"ConfirmedAt\" IS NOT NULL", 1),
        ("السلامة", "بلاغ مفتوح", "safety.incidents WHERE \"Status\"=0", 1),
        ("السلامة", "بلاغ قيد التحقيق", "safety.incidents WHERE \"Status\"=1", 1),
        ("السلامة", "بلاغ محلول", "safety.incidents WHERE \"Status\"=2", 1),
        .. Each("السلامة", "safety.incidents", "\"Category\"", 1, ("استغاثة", "sos"), ("حادث", "accident"), ("أخرى", "other")),
        .. Each("مراقبة المخاطر", "administration.risk_reviews", "\"Rule\"", 1, ("محاولات شحن فاشلة", "failed_top_ups"), ("دفع مكرر", "duplicate_payment"), ("تحويل سريع", "quick_transfer"),
            ("سحب غير معتاد", "unusual_withdrawal"), ("محفظة سحب مشتركة", "shared_payout_account"), ("رحلات متكررة لشخصين", "repeated_pair")),
        .. Each("مراقبة المخاطر", "administration.risk_reviews", "\"Status\"", 1, ("تنتظر", "Pending"), ("سليمة", "Cleared"), ("مؤكدة", "Confirmed")),
        ("المناطق والتوزيع", "منطقة خدمة لكل مدينة", "geography.service_zones WHERE \"Enabled\"", DemoWorld.Cities.Length),
        ("المناطق والتوزيع", "منطقة جديدة تنتظر شخصًا ثانيًا", "\"authorization\".audit_entries WHERE \"Action\"='zone.propose'", 1),
        ("المناطق والتوزيع", "قواعد توزيع عدّلها المالك", "\"authorization\".audit_entries WHERE \"Action\"='dispatch.update'", 1),
        ("الإدارة", "موظفون", "\"authorization\".staff_assignments", 15),
        ("الإدارة", "تعديلات الإعدادات", "administration.setting_revisions", 5),
        ("الإدارة", "طلب ينتظر شخصًا ثانيًا", "\"authorization\".change_proposals", 1),
        ("الإدارة", "تعديلات الأسعار", "pricing.tariff_revisions WHERE \"Version\">1", 1),
        ("الإدارة", "سجل التدقيق", "\"authorization\".audit_entries", 100),
        ("الإدارة", "تقرير جاهز", "reporting.exports WHERE status='Ready'", 1),
    ];

    private static IEnumerable<(string, string, string, int)> Each(string group, string table, string column, int least, params (string Name, string Value)[] values) =>
        values.Select(v => (group, v.Name, $"{table} WHERE {column}='{v.Value}'", least));

    public static async Task<bool> ReportAsync(NpgsqlDataSource data, string file, bool full)
    {
        var text = new StringBuilder("# ما في قاعدة بيانات العرض\n"); var missing = new List<string>(); var group = "";
        foreach (var (section, name, from, least) in All)
        {
            await using var command = data.CreateCommand("SELECT count(*) FROM " + from);
            var count = (long)(await command.ExecuteScalarAsync())!;
            if (section != group) text.Append(CultureInfo.InvariantCulture, $"\n## {group = section}\n\n| السيناريو | العدد |\n|---|---:|\n");
            text.Append(CultureInfo.InvariantCulture, $"| {name} | {count}{(count < least ? " ⚠" : "")} |\n");
            if (count < least) missing.Add($"{section}: {name} ({count} of {least})");
        }
        await File.WriteAllTextAsync(file, text.ToString());
        Console.WriteLine($"Scenarios: {All.Length - missing.Count} of {All.Length}");
        foreach (var one in missing) Console.WriteLine($"Missing: {one}");
        return !full || missing.Count == 0;
    }
}
