namespace Nuqla.Application.Common;

public sealed class AppFault(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public static AppFault Invalid(string message) => new(400, "validation_failed", message);
    public static AppFault Missing() => new(404, "not_found", "المورد غير موجود");
    public static AppFault Forbidden() => new(403, "forbidden", "ليست لديك صلاحية لهذا الإجراء");
    public static AppFault Version() => new(412, "version_conflict", "تغيرت البيانات؛ حدّث الصفحة وأعد المحاولة");
}
