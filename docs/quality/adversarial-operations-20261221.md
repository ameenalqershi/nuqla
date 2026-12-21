# تقرير الاختبارات الخصومية للعمليات — 21 ديسمبر 2026

## منهجية وأدلة قابلة لإعادة الإنتاج

- المرجع البرمجي: main `97147baa2267b1b280f3e82c06c91fb85e42dadc`؛ حزمة الاختبارات `10f35d901f023e51573e2925ad6ab20185f1e095`. لا تغيير لكود الإنتاج أو Flutter أو التصميم أو عقود API.
- التشغيل [GitHub Actions 50863856117](https://github.com/ameenalqershi/nuqla/actions/runs/50863856117)، على PostgreSQL 17 فعلي و.NET 10، عبر TestServer. جميع الاختبارات على GitHub فقط؛ لا تشغيل محلي على VPS أو بيانات دفع إنتاجية.
- مصفوفة العقد تقرأ OpenAPI والـfixtures مباشرة؛ لا قائمة انتقائية مخفية للعمليات. الجلسات حقيقية ومخزنة بقاعدة الاختبار (مجهول، مزور، الراكب، الكابتن، المالك، موظف ضيق الصلاحيات). تهيئة مزود الدفع تجريبية؛ منع الاتصالات الخارجية؛ بيانات اختبار مصطنعة.
- ثلاثة أنواع مستقلة: مصفوفة البرنامج المكوَّن فعليًا، مراقبة عقد الردود في الاختبارات التكاملية القائمة (تشمل hosts تُمكّن مسارات يدويًا)، وتحوير طلبات صحيحة قبل تنفيذ الأصل في نفس البيئة. لا يُعد مجرد وجود عملية أو نجاح عينة عقد إثباتًا لمتطلب العمل.
- الآثار الخام: `matrix.jsonl` و`matrix-summary.json` و`matrix.trx`، `wire.jsonl` و`wire-summary.json` و`wire.trx`، `paired.jsonl` و`paired-summary.json` و`paired.trx` بحسب الوظائف المتاحة في Actions؛ `commit.txt` لكل وظيفة؛ احتفاظ 30 يومًا.
- [المقارنة المالية السابقة](finance-adversarial-20261220.md): 23 نجاحًا و3 فشل على المرجع التاريخي، ثم 26/26 بعد إصلاح نطاق المدينة. الإصلاح مدرج في main الحالي. لم تُضف موافقة موظف ثان وفق قرار المالك.

## النتيجة الرقمية

| المقياس | النتيجة |
|---|---:|
| عمليات العقد المفحوصة | 193/193 |
| إجمالي صفوف دليل المصفوفة (طلبات/جرد/بصمات، **ليست كلها حالات xUnit مستقلة**) | 3946 |
| نتائج ناجحة | 3743 |
| نتائج فشل مثبتة | 3 |
| فجوات موثقة مسبقًا | 2 |
| نتائج غير حاسمة | 198 |
| xUnit المالي + المصفوفة | 31 ناجح، 1 فاشل من 32 |

- جلسات غير صحيحة: passed=362.
- أدوار وصلاحيات خاطئة: passed=406.
- JSON معطوب/مكرر/ناقص: passed=540.
- تحويرات الحقول المفردة: passed=1638.
- حدود التصفح: passed=160.
- رمز مشاركة الرحلة: passed=4.
- بصمات جداول العمل: passed=445.
- ترويسات ملزمة: inconclusive=198.

## نتائج الفشل المثبتة في البرنامج الفعلي

| العملية | المسار | HTTP | التصنيف | ارتباط الشاشات في العقد |
|---|---|---:|---|---|
| `listVehicles` | `GET /api/v1/vehicles` | 404 | مسار عقد غير مفعّل | Control-11 |
| `listCaptainLocations` | `GET /api/v1/captains/locations` | 404 | مسار عقد غير مفعّل | Control-02, Control-67 |
| `getMapContext` | `POST /api/v1/locations/context` | 404 | مسار عقد غير مفعّل | Rider-02, Rider-03, Rider-04, Rider-05, Rider-06, Rider-09, Rider-20, Rider-30, Captain-01, Captain-02, Captain-03, Captain-04, Captain-06, Captain-10, Control-02, Control-04 |
| `listEvents` | `GET /api/v1/events` | 404 | فجوة موثقة مسبقًا | Control-01, Control-69 |
| `getReportSummary` | `POST /api/v1/reports/summary` | 404 | فجوة موثقة مسبقًا | Control-22, Control-27, Control-28, Control-45, Control-46, Control-71, Control-72, Control-73 |

العمليات الخمس تعيد 404 وهي غائبة عن جدول endpoints في البرنامج المكوَّن. رابطها التعاقدي يشمل **28 شاشة من 188**؛ لا يثبت أن جميع تلك الشاشات معطلة، لأن بعضها قد يستخدم بديلًا. `getReportSummary` و`listEvents` لهما استثناء في `tools/verify-api-coverage.mjs`. الثلاثة الأخرى تُفعَّل يدويًا في اختبارات مضبوطة لا في Program: `MapGeographyContext` و`MapCaptainLocationReads` في `TrackingEndpoints.cs` و`MapScopedFleetVehicleReader` في `FleetEndpoints.cs`. قرار القبول: تحديد هل يجب تفعيل المسارات فعليًا أم تعديل العقد وربط الشاشة بالبديل؛ لا يُغيَّر العقد لإخفاء الفشل.

## الردود الفعلية والتحوير المقارن

- مراقب عقد الردود: 6109 ردًا مرصودًا، 193/193 عملية مع رد ناجح في بيئات الاختبار، 0 رد نجاح غير مطابق، 10 رد خطأ عميل غير مطابق، غير مفروز تنبيه من مصادقة الاختبار الوهمية. xUnit: 771 ناجح، 0 فاشل.
- لا تُعد المسارات التي تمكّنها الاختبارات يدويًا متاحة في المنتج. الردود لا تثبت صحة الحسابات الدلالية كاملة.
- التحوير المقارن: 116 عملية مرصودة و116 عملية لها أصل ناجح؛ النتائج: inconclusive=352, passed=232, failed=2. xUnit: 771 ناجح، 0 فاشل.

| العملية | التحوير | HTTP للطلب المحوَّر | HTTP للأصل | النتيجة |
|---|---|---:|---:|---|
| decideSettlement | real-request-without-idempotency | 200 | 200 | failed |
| createTripContact | real-request-without-idempotency | 200 | 200 | failed |

### عيبان في تطبيق الترويسة المطلوبة (إعادة إنتاج من طلب صالح)

1. **FIN-IDEMP-01 — `decideSettlement`:** `POST /api/v1/settlements/{id}/decision`. موظف مخول في نطاق مورده، تسوية موجودة، نسخة صحيحة، جسم صالح (مرجع السداد وطريقة التحصيل)، مع حذف `Idempotency-Key` فقط. المتوقع رفض الطلب، الفعلي 200. الأصل بالمفتاح 200. `CashSettlementApprovalRegistration.cs` يستدعي `CollectAsync` دون قراءة المفتاح. الخدمة لديها قفل مالي، تحقق إصدار، وإعادة آمنة بحسب المرجع والطريقة؛ لا ندعي خصمًا مزدوجًا أو سرقة أو تجاوزًا لحقوق الموظف. الشاشات في العقد: Control-33. درجة الأولوية مرتفعة لمسار مالي؛ قرار الإصلاح هو تطبيق المفتاح الملزم أو تغيير العقد والعميل بموافقة صريحة.
2. **SAF-IDEMP-01 — `createTripContact`:** `POST /api/v1/trips/{id}/contact`. هوية حقيقية مخولة، رحلة موجودة وجسم صالح، حذف المفتاح فقط: 200؛ الأصل 200. `TripReadEndpoints.cs` يستدعي `TripContactService.OpenAsync` دون مفتاح؛ الخدمة تعيد رقم التواصل المؤقت وتكتب أثرًا تدقيقيًا عند فتحه من موظف. لا ندعي كشف رقم لمستخدم غير مخول أو تكرار سجل موظف من هذا التشغيل. الشاشات في العقد: Captain-03/04/06، Rider-33/34/36، Control-21/40.

المساران مثبتان أيضًا في تركيب الإنتاج `CashCycleComposition.cs`، وليس فقط في host الاختبار. جميع اختبارات xUnit الأصلية في تشغيل التحوير نجحت؛ الفشل ظهر من بوابة الدليل الجديدة المستقلة، لا من فشل تجهيز الاختبار. لا تساوي مخالفة المفتاح غياب كل دفاعات التكرار.

**تنبيه نزاهة الدليل:** 10 ردود 401/403 بلا Problem JSON في 7 عمليات ADM-01 من مراقب العقد الأول. تتطابق مع رفض `ReportingHttpTests.cs` الذي يستخدم مصادقة `test` الوهمية وواجهات مصدر مضبوطة. ليست عيوب إنتاج مؤكدة. مراجعة مراقب الردود أضيفت في af7599a، وتشغيل التحقق المصنف [50864754816](https://github.com/ameenalqershi/nuqla/actions/runs/50864754816)، يحتفظ بالردود الوهمية ولا يخفيها.

قبول طلب مخالف للعقد مع نجاح الطلب الأصلي يثبت عدم رفض المخالفة ضمن تلك البيئة؛ قبول المحوَّر مع فشل الأصل يُحفظ كمرشح يحتاج إعادة إنتاج مستقل (قد يكون المحوّر أحدث تغييرًا). الرفض بسبب المورد أو التعارض أو معدل الطلبات ليس دليلًا على رفض الترويسة نفسها. طلب HTTP 400/422 مع الأصل الناجح أقوى من رفض عينة مجهولة المورد.

## مصفوفة العمليات الكاملة

مفتاح الأعمدة: الأعداد بصيغة **ناجح/فشل/غير حاسم**؛ — تعني أن نوع الاختبار غير منطبق أو لم يُرصد. أعمدة الردود: نجاح/إجمالي. جرد المسارات منفصل عن النجاح في host خاص. لا تُفسَّر نسب المصفوفة كاكتمال المشروع.

| المجال | العملية | المسار | الجرد | مصادقة/دور | JSON | حقول | ترويسات | استعلام | حالة قاعدة البيانات | الردود | التحوير المقارن |
|---|---|---|---|---|---|---|---|---|---|---|---|
| ADM-01 | `createExport` | `POST /api/v1/reports/exports` | passed | 5/0/0 | 6/0/0 | 29/0/0 | 0/0/2 | — | 4/0/0 | 7/25 | 2/0/0 |
| ADM-01 | `getAnalyticsSummary` | `GET /api/v1/dashboard/analytics` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 4/13 | — |
| ADM-01 | `getCaptainReport` | `POST /api/v1/reports/captains/summary` | passed | 5/0/0 | 6/0/0 | 19/0/0 | — | — | 3/0/0 | 2/13 | 1/0/0 |
| ADM-01 | `getDashboard` | `GET /api/v1/dashboard` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 8/17 | — |
| ADM-01 | `getDemandForecast` | `GET /api/v1/demand-forecast` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 1/7 | — |
| ADM-01 | `getExport` | `GET /api/v1/reports/exports/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 4/21 | — |
| ADM-01 | `getPaymentReport` | `POST /api/v1/reports/payments/summary` | passed | 5/0/0 | 6/0/0 | 19/0/0 | — | — | 3/0/0 | 2/13 | 1/0/0 |
| ADM-01 | `getReportSummary` | `POST /api/v1/reports/summary` | gap | — | — | — | — | — | — | 1/2 | — |
| ADM-01 | `getRevenueReport` | `POST /api/v1/reports/revenue/summary` | passed | 5/0/0 | 6/0/0 | 19/0/0 | — | — | 3/0/0 | 9/23 | 1/0/0 |
| ADM-01 | `getRiderReport` | `POST /api/v1/reports/riders/summary` | passed | 5/0/0 | 6/0/0 | 19/0/0 | — | — | 3/0/0 | 2/14 | 1/0/0 |
| ADM-01 | `getTripReport` | `POST /api/v1/reports/trips/summary` | passed | 5/0/0 | 6/0/0 | 19/0/0 | — | — | 3/0/0 | 11/24 | 1/0/0 |
| ADM-01 | `listEvents` | `GET /api/v1/events` | gap | — | — | — | — | — | — | 2/4 | — |
| ADM-01 | `queryReport` | `POST /api/v1/reports/query` | passed | 5/0/0 | 6/0/0 | 29/0/0 | — | 4/0/0 | 3/0/0 | 2/15 | — |
| ADM-02 | `getAuditDetail` | `GET /api/v1/audit/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 1/9 | — |
| ADM-02 | `getTripEvents` | `GET /api/v1/trips/{id}/events` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 8/18 | 2/0/0 |
| ADM-02 | `listAudit` | `GET /api/v1/audit` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 2/7 | 1/0/0 |
| ADM-02 | `listSettings` | `GET /api/v1/settings` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 6/13 | 1/0/0 |
| ADM-02 | `systemStatus` | `GET /api/v1/system/status` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 4/10 | — |
| ADM-02 | `updateSetting` | `PUT /api/v1/settings/{key}` | passed | 5/0/0 | 6/0/0 | 5/0/0 | 0/0/2 | — | 4/0/0 | 27/44 | 2/0/6 |
| CAP-01 | `completeDocumentUpload` | `POST /api/v1/captains/me/documents/uploads/{id}/complete` | passed | 4/0/0 | — | — | 0/0/2 | — | 2/0/0 | 9/17 | 1/0/0 |
| CAP-01 | `createDocumentUpload` | `POST /api/v1/captains/me/documents/upload` | passed | 4/0/0 | 6/0/0 | 19/0/0 | 0/0/2 | — | 4/0/0 | 9/18 | 2/0/0 |
| CAP-01 | `getCaptain` | `GET /api/v1/captains/me` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 49/62 | — |
| CAP-01 | `getCaptainById` | `GET /api/v1/captains/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 12/32 | — |
| CAP-01 | `getDocumentUploadState` | `GET /api/v1/captains/me/documents/uploads/{id}` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 2/11 | — |
| CAP-01 | `getFleetManagementSummary` | `GET /api/v1/captains/summary` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 1/6 | — |
| CAP-01 | `getVehicleFleetSummary` | `GET /api/v1/vehicles/summary` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 7/12 | — |
| CAP-01 | `listCaptainDocuments` | `GET /api/v1/captains/{id}/documents` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 24/62 | 1/0/0 |
| CAP-01 | `listCaptains` | `GET /api/v1/captains` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 80/103 | 1/0/0 |
| CAP-01 | `listDocuments` | `GET /api/v1/captains/me/documents` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 6/14 | 2/0/0 |
| CAP-01 | `registerCaptain` | `POST /api/v1/captains/me/registration` | passed | 4/0/0 | 6/0/0 | 7/0/0 | 0/0/2 | — | 4/0/0 | 4/13 | 2/0/0 |
| CAP-01 | `reviewCaptain` | `POST /api/v1/captains/{id}/decision` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 4/23 | 3/0/0 |
| CAP-01 | `reviewDocument` | `POST /api/v1/documents/{id}/decision` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 8/31 | 3/0/0 |
| CAP-01 | `submitCaptainIdentity` | `POST /api/v1/captains/me/identity` | passed | 4/0/0 | 6/0/0 | 19/0/0 | 0/0/2 | — | 4/0/0 | 3/14 | 2/0/0 |
| CAP-01 | `submitDocument` | `POST /api/v1/captains/me/documents` | passed | 4/0/0 | 6/0/0 | 10/0/0 | 0/0/2 | — | 4/0/0 | 4/18 | 2/0/12 |
| CAP-02 | `listCategories` | `GET /api/v1/vehicle-categories` | passed | 3/0/0 | — | — | — | 4/0/0 | 1/0/0 | 24/41 | 1/0/0 |
| CAP-02 | `listVehicles` | `GET /api/v1/vehicles` | failed | — | — | — | — | — | — | 1/5 | 1/0/0 |
| CAP-02 | `requestCategoryApproval` | `POST /api/v1/vehicle-categories/{id}/approval-requests` | passed | 5/0/0 | 6/0/0 | 12/0/0 | 0/0/4 | — | 4/0/0 | 4/15 | 3/0/9 |
| CAP-02 | `reviewVehicle` | `POST /api/v1/vehicles/{id}/decision` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 4/27 | 3/0/9 |
| CAP-02 | `setAvailability` | `PUT /api/v1/captains/me/availability` | passed | 4/0/0 | 6/0/0 | 26/0/0 | 0/0/2 | — | 4/0/0 | 11/29 | 2/0/0 |
| CAP-02 | `setHomewardMode` | `PUT /api/v1/captains/me/homeward-mode` | passed | 4/0/0 | 6/0/0 | 21/0/0 | 0/0/2 | — | 4/0/0 | 12/30 | 2/0/4 |
| CAP-02 | `updateCategory` | `PUT /api/v1/vehicle-categories/{id}` | passed | 5/0/0 | 6/0/0 | 12/0/0 | 0/0/2 | — | 4/0/0 | 4/21 | 2/0/8 |
| CAP-02 | `updateVehicle` | `PUT /api/v1/captains/me/vehicle` | passed | 4/0/0 | 6/0/0 | 26/0/0 | 0/0/2 | — | 4/0/0 | 4/17 | 2/0/6 |
| CUS-01 | `confirmPhoneChange` | `POST /api/v1/me/phone-change/confirm` | passed | 3/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 2/13 | — |
| CUS-01 | `getPreferences` | `GET /api/v1/me/preferences` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 2/7 | — |
| CUS-01 | `getProfile` | `GET /api/v1/me` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 38/84 | — |
| CUS-01 | `getRider` | `GET /api/v1/riders/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 13/31 | — |
| CUS-01 | `listRiders` | `GET /api/v1/riders` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 21/28 | 1/0/0 |
| CUS-01 | `requestDeletion` | `POST /api/v1/me/deletion` | passed | 3/0/0 | 6/0/0 | 12/0/0 | 0/0/2 | — | 4/0/0 | 3/19 | — |
| CUS-01 | `requestDeletionChallenge` | `POST /api/v1/me/deletion/challenge` | passed | 3/0/0 | — | — | 0/0/2 | — | 2/0/0 | 4/11 | — |
| CUS-01 | `requestPhoneChange` | `POST /api/v1/me/phone-change/challenge` | passed | 3/0/0 | 6/0/0 | 4/0/0 | 0/0/2 | — | 4/0/0 | 2/12 | — |
| CUS-01 | `updatePreferences` | `PUT /api/v1/me/preferences` | passed | 3/0/0 | 6/0/0 | 14/0/0 | — | — | 3/0/0 | 34/43 | 1/0/0 |
| CUS-01 | `updateProfile` | `PUT /api/v1/me` | passed | 3/0/0 | 6/0/0 | 7/0/0 | 0/0/2 | — | 4/0/0 | 6/23 | 4/0/0 |
| CUS-02 | `deletePlace` | `DELETE /api/v1/me/places/{id}` | passed | 4/0/0 | — | — | 0/0/2 | — | 2/0/0 | 3/14 | 1/0/2 |
| CUS-02 | `listCities` | `GET /api/v1/cities` | passed | 3/0/0 | — | — | — | 4/0/0 | 1/0/0 | 5/11 | 2/0/0 |
| CUS-02 | `listPlaces` | `GET /api/v1/me/places` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 16/30 | 2/0/0 |
| CUS-02 | `reverseGeocode` | `POST /api/v1/locations/reverse` | passed | 3/0/0 | 6/0/0 | 10/0/0 | — | — | 3/0/0 | 4/18 | — |
| CUS-02 | `savePlace` | `POST /api/v1/me/places` | passed | 4/0/0 | 6/0/0 | 35/0/0 | 0/0/2 | — | 4/0/0 | 18/36 | 2/0/0 |
| CUS-02 | `searchLocations` | `POST /api/v1/locations/search` | passed | 3/0/0 | 6/0/0 | 16/0/0 | — | 4/0/0 | 3/0/0 | 4/20 | — |
| CUS-02 | `updatePlace` | `PUT /api/v1/me/places/{id}` | passed | 4/0/0 | 6/0/0 | 35/0/0 | 0/0/2 | — | 4/0/0 | 4/17 | 4/0/6 |
| DSP-01 | `acceptOffer` | `POST /api/v1/offers/{id}/accept` | passed | 4/0/0 | — | — | 0/0/4 | — | 2/0/0 | 16/47 | — |
| DSP-01 | `listDispatchCandidates` | `GET /api/v1/trips/{id}/candidates` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 2/28 | — |
| DSP-01 | `listDispatchRules` | `GET /api/v1/dispatch-rules` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 10/16 | 1/0/0 |
| DSP-01 | `listOffers` | `GET /api/v1/offers` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 17/33 | 1/0/0 |
| DSP-01 | `reassignTrip` | `POST /api/v1/trips/{id}/reassign` | passed | 5/0/0 | 6/0/0 | 9/0/0 | 0/0/4 | — | 4/0/0 | 2/36 | — |
| DSP-01 | `rejectOffer` | `POST /api/v1/offers/{id}/reject` | passed | 4/0/0 | 6/0/0 | 5/0/0 | 0/0/4 | — | 4/0/0 | 6/25 | 3/0/9 |
| DSP-01 | `updateDispatch` | `PUT /api/v1/dispatch-rules/{id}` | passed | 5/0/0 | 6/0/0 | 36/0/0 | 0/0/2 | — | 4/0/0 | 4/31 | 2/0/14 |
| ENG-01 | `checkCoupon` | `POST /api/v1/coupons/check` | passed | 4/0/0 | 6/0/0 | 6/0/0 | — | — | 3/0/0 | 30/44 | 1/0/2 |
| ENG-01 | `createPromotion` | `POST /api/v1/promotions` | passed | 5/0/0 | 6/0/0 | 52/0/0 | 0/0/2 | — | 4/0/0 | 25/47 | 2/0/0 |
| ENG-01 | `getReferral` | `GET /api/v1/referral` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 6/14 | — |
| ENG-01 | `listIncentives` | `GET /api/v1/incentives` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 4/11 | 1/0/0 |
| ENG-01 | `listPromotions` | `GET /api/v1/promotions` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 33/46 | 1/0/0 |
| ENG-01 | `redeemReferral` | `POST /api/v1/referral/redemptions` | passed | 4/0/0 | 6/0/0 | 3/0/0 | — | — | 3/0/0 | 3/15 | 1/0/3 |
| ENG-01 | `updatePromotion` | `PUT /api/v1/promotions/{id}` | passed | 5/0/0 | 6/0/0 | 52/0/0 | 0/0/2 | — | 4/0/0 | 13/48 | 2/0/4 |
| ENG-02 | `addTicketMessage` | `POST /api/v1/tickets/{id}/messages` | passed | 3/0/0 | 6/0/0 | 8/0/0 | 0/0/2 | — | 4/0/0 | 9/25 | 2/0/6 |
| ENG-02 | `closeTicket` | `POST /api/v1/tickets/{id}/close` | passed | 5/0/0 | 6/0/0 | 5/0/0 | 0/0/4 | — | 4/0/0 | 5/21 | 3/0/0 |
| ENG-02 | `completeAttachmentUpload` | `POST /api/v1/attachments/uploads/{id}/complete` | passed | 3/0/0 | — | — | 0/0/2 | — | 2/0/0 | 5/14 | 1/0/1 |
| ENG-02 | `createAttachmentUpload` | `POST /api/v1/attachments/uploads` | passed | 3/0/0 | 6/0/0 | 19/0/0 | 0/0/2 | — | 4/0/0 | 6/38 | 2/0/0 |
| ENG-02 | `createTicket` | `POST /api/v1/tickets` | passed | 3/0/0 | 6/0/0 | 17/0/0 | 0/0/2 | — | 4/0/0 | 34/47 | 2/0/0 |
| ENG-02 | `getAttachmentAccess` | `GET /api/v1/attachments/{id}/access` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 13/44 | — |
| ENG-02 | `getAttachmentUploadState` | `GET /api/v1/attachments/uploads/{id}` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 5/14 | — |
| ENG-02 | `getSupportContact` | `GET /api/v1/support/contact` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 5/11 | — |
| ENG-02 | `getSupportSummary` | `GET /api/v1/tickets/summary` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 3/9 | — |
| ENG-02 | `getTicket` | `GET /api/v1/tickets/{id}` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 6/27 | — |
| ENG-02 | `listNotifications` | `GET /api/v1/notifications` | passed | 3/0/0 | — | — | — | 4/0/0 | 1/0/0 | 27/48 | 1/0/0 |
| ENG-02 | `listTickets` | `GET /api/v1/tickets` | passed | 3/0/0 | — | — | — | 4/0/0 | 1/0/0 | 30/42 | 1/0/0 |
| ENG-02 | `previewNotification` | `POST /api/v1/notifications/preview` | passed | 5/0/0 | 6/0/0 | 16/0/0 | — | — | 3/0/0 | 17/46 | 1/0/2 |
| ENG-02 | `readNotification` | `POST /api/v1/notifications/{id}/read` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 15/44 | — |
| ENG-02 | `registerPushDevice` | `PUT /api/v1/notifications/devices/current` | passed | 3/0/0 | 6/0/0 | 7/0/0 | — | — | 3/0/0 | 3/9 | 1/0/1 |
| ENG-02 | `sendNotification` | `POST /api/v1/notifications` | passed | 5/0/0 | 6/0/0 | 4/0/0 | 0/0/2 | — | 4/0/0 | 9/26 | 2/0/2 |
| ENG-02 | `updateTicket` | `PUT /api/v1/tickets/{id}` | passed | 5/0/0 | 6/0/0 | 14/0/0 | 0/0/2 | — | 4/0/0 | 4/19 | 2/0/2 |
| FIN-01 | `addExpense` | `POST /api/v1/expenses` | passed | 4/0/0 | 6/0/0 | 20/0/0 | 0/0/2 | — | 4/0/0 | 15/29 | 2/0/4 |
| FIN-01 | `createPayoutMethod` | `POST /api/v1/payout-methods` | passed | 4/0/0 | 6/0/0 | 8/0/0 | 0/0/2 | — | 4/0/0 | 27/40 | 2/0/0 |
| FIN-01 | `decideReconciliation` | `POST /api/v1/reconciliations/{id}/decision` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 4/22 | 3/0/6 |
| FIN-01 | `decideSettlement` | `POST /api/v1/settlements/{id}/decision` | passed | 5/0/0 | 6/0/0 | 14/0/0 | 0/0/4 | — | 4/0/0 | 3/19 | 2/1/8 |
| FIN-01 | `decideWithdrawal` | `POST /api/v1/withdrawals/{id}/decision` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 13/35 | 3/0/12 |
| FIN-01 | `deleteExpense` | `DELETE /api/v1/expenses/{id}` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 1/13 | — |
| FIN-01 | `getCaptainPerformance` | `GET /api/v1/captains/me/performance` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 2/8 | — |
| FIN-01 | `getEarnings` | `GET /api/v1/earnings` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 21/35 | — |
| FIN-01 | `getExpenseSummary` | `GET /api/v1/expenses/summary` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 2/11 | — |
| FIN-01 | `getFinancialDashboard` | `GET /api/v1/dashboard/financial` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 20/32 | — |
| FIN-01 | `getLastShift` | `GET /api/v1/captains/me/last-shift` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 1/9 | — |
| FIN-01 | `getReconciliation` | `GET /api/v1/reconciliations/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 4/19 | — |
| FIN-01 | `getSettlement` | `GET /api/v1/settlements/{id}` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 7/20 | — |
| FIN-01 | `getTripFinancialSummary` | `GET /api/v1/trips/{id}/financial-summary` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 19/35 | — |
| FIN-01 | `getWithdrawal` | `GET /api/v1/withdrawals/{id}` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 13/28 | — |
| FIN-01 | `listExpenses` | `GET /api/v1/expenses` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 8/15 | 1/0/0 |
| FIN-01 | `listPayoutMethods` | `GET /api/v1/payout-methods` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 5/11 | 1/0/0 |
| FIN-01 | `listReconciliations` | `GET /api/v1/reconciliations` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 9/19 | 1/0/0 |
| FIN-01 | `listSettlements` | `GET /api/v1/settlements` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 6/19 | 1/0/0 |
| FIN-01 | `listWithdrawals` | `GET /api/v1/withdrawals` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 10/18 | 1/0/0 |
| FIN-01 | `requestSettlementApproval` | `POST /api/v1/settlements/{id}/approval-requests` | passed | 5/0/0 | 6/0/0 | 14/0/0 | 0/0/4 | — | 4/0/0 | 22/37 | 3/0/3 |
| FIN-01 | `requestWithdrawal` | `POST /api/v1/withdrawals` | passed | 4/0/0 | 6/0/0 | 15/0/0 | 0/0/2 | — | 4/0/0 | 37/56 | 2/0/6 |
| FIN-01 | `updatePayoutMethod` | `PUT /api/v1/payout-methods/{id}` | passed | 4/0/0 | 6/0/0 | 8/0/0 | 0/0/2 | — | 4/0/0 | 1/14 | 2/0/10 |
| FND-01 | `health` | `GET /api/v1/health` | passed | — | — | — | — | — | — | 2/2 | — |
| ID-01 | `adminLogin` | `POST /api/v1/auth/admin` | passed | — | 6/0/0 | 8/0/0 | — | — | 2/0/0 | 4/10 | — |
| ID-01 | `logout` | `POST /api/v1/auth/logout` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 8/14 | — |
| ID-01 | `refreshSession` | `POST /api/v1/auth/refresh` | passed | — | 6/0/0 | 3/0/0 | — | — | 2/0/0 | 26/66 | — |
| ID-01 | `requestOtp` | `POST /api/v1/auth/otp` | passed | — | 6/0/0 | 12/0/0 | — | — | 2/0/0 | 70/77 | — |
| ID-01 | `verifyOtp` | `POST /api/v1/auth/otp/verify` | passed | — | 6/0/0 | 8/0/0 | — | — | 2/0/0 | 61/86 | — |
| ID-02 | `activateStaff` | `POST /api/v1/auth/admin/activate` | passed | — | 6/0/0 | 9/0/0 | — | — | 2/0/0 | 4/12 | — |
| ID-02 | `changeCaptainAccount` | `POST /api/v1/captains/{id}/account-actions` | passed | 5/0/0 | 6/0/0 | 12/0/0 | 0/0/4 | — | 4/0/0 | 4/21 | 3/0/12 |
| ID-02 | `changeRiderAccount` | `POST /api/v1/riders/{id}/account-actions` | passed | 5/0/0 | 6/0/0 | 12/0/0 | 0/0/4 | — | 4/0/0 | 5/29 | 3/0/15 |
| ID-02 | `createStaff` | `POST /api/v1/staff` | passed | 5/0/0 | 6/0/0 | 18/0/0 | 0/0/2 | — | 4/0/0 | 3/15 | 2/0/4 |
| ID-02 | `decideApproval` | `POST /api/v1/approvals/{id}/decision` | passed | 5/0/0 | 6/0/0 | 12/0/0 | 0/0/4 | — | 4/0/0 | 4/21 | 3/0/3 |
| ID-02 | `getApproval` | `GET /api/v1/approvals/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 5/15 | — |
| ID-02 | `getSecurityPolicy` | `GET /api/v1/security/policy` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 2/8 | — |
| ID-02 | `listApprovals` | `GET /api/v1/approvals` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 6/17 | 1/0/0 |
| ID-02 | `listStaff` | `GET /api/v1/staff` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 2/8 | 1/0/0 |
| ID-02 | `listStaffRoles` | `GET /api/v1/staff/roles` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 2/8 | 1/0/0 |
| ID-02 | `updateSecurityPolicy` | `PUT /api/v1/security/policy` | passed | 5/0/0 | 6/0/0 | 18/0/0 | 0/0/4 | — | 4/0/0 | 2/16 | 3/0/15 |
| ID-02 | `updateStaff` | `PUT /api/v1/staff/{id}` | passed | 5/0/0 | 6/0/0 | 18/0/0 | 0/0/2 | — | 4/0/0 | 3/12 | 2/0/2 |
| ID-02 | `updateStaffRole` | `PUT /api/v1/staff/roles/{id}` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/2 | — | 4/0/0 | 1/14 | 2/0/4 |
| MAP-01 | `createZone` | `POST /api/v1/zones` | passed | 5/0/0 | 6/0/0 | 32/0/0 | 0/0/2 | — | 4/0/0 | 6/28 | 2/0/0 |
| MAP-01 | `getDemandMap` | `GET /api/v1/demand-map` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 2/10 | — |
| MAP-01 | `getFleetSnapshot` | `GET /api/v1/fleet/snapshot` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 4/11 | — |
| MAP-01 | `getMapContext` | `POST /api/v1/locations/context` | failed | — | — | — | — | — | — | 1/8 | — |
| MAP-01 | `getTripLocation` | `GET /api/v1/trips/{id}/location` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 5/49 | — |
| MAP-01 | `getTripRoute` | `GET /api/v1/trips/{id}/route` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 5/33 | — |
| MAP-01 | `listCaptainLocations` | `GET /api/v1/captains/locations` | failed | — | — | — | — | — | — | 1/7 | — |
| MAP-01 | `listZoneRequests` | `GET /api/v1/zones/approval-requests` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 4/9 | 1/0/0 |
| MAP-01 | `listZones` | `GET /api/v1/zones` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 10/21 | 1/0/0 |
| MAP-01 | `requestZoneApproval` | `POST /api/v1/zones/approval-requests` | passed | 5/0/0 | 6/0/0 | 41/0/0 | 0/0/2 | — | 4/0/0 | 4/23 | 2/0/16 |
| MAP-01 | `updateLocation` | `POST /api/v1/captains/me/location` | passed | 4/0/0 | 6/0/0 | 28/0/0 | — | — | 4/0/0 | 326/346 | — |
| MAP-01 | `updateZone` | `PUT /api/v1/zones/{id}` | passed | 5/0/0 | 6/0/0 | 32/0/0 | 0/0/2 | — | 4/0/0 | 3/27 | 2/0/2 |
| PAY-01 | `createTopUp` | `POST /api/v1/wallet/top-ups` | passed | 4/0/0 | 6/0/0 | 4/0/0 | 0/0/2 | — | 4/0/0 | 58/74 | 2/0/0 |
| PAY-01 | `getRiderWallet` | `GET /api/v1/riders/{id}/wallet` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 1/11 | — |
| PAY-01 | `getWallet` | `GET /api/v1/wallet` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 136/146 | — |
| PAY-01 | `listLedgerEntries` | `GET /api/v1/wallet/entries` | passed | 3/0/0 | — | — | — | 4/0/0 | 1/0/0 | 11/27 | 2/0/0 |
| PAY-01 | `quoteTopUp` | `POST /api/v1/wallet/top-up-quotes` | passed | 4/0/0 | 6/0/0 | 15/0/0 | — | — | 3/0/0 | 55/74 | 1/0/0 |
| PAY-01 | `quoteTransfer` | `POST /api/v1/wallet/transfer-quotes` | passed | 4/0/0 | 6/0/0 | 17/0/0 | — | — | 3/0/0 | 11/25 | 1/0/2 |
| PAY-01 | `transferFunds` | `POST /api/v1/wallet/transfers` | passed | 4/0/0 | 6/0/0 | 4/0/0 | 0/0/2 | — | 4/0/0 | 14/31 | 2/0/0 |
| PAY-02 | `createPayment` | `POST /api/v1/payments` | passed | 4/0/0 | 6/0/0 | 19/0/0 | 0/0/2 | — | 4/0/0 | 44/69 | 2/0/2 |
| PAY-02 | `createRefund` | `POST /api/v1/refunds` | passed | 5/0/0 | 6/0/0 | 22/0/0 | 0/0/2 | — | 4/0/0 | 30/49 | 2/0/0 |
| PAY-02 | `createTip` | `POST /api/v1/tips` | passed | 4/0/0 | 6/0/0 | 15/0/0 | 0/0/2 | — | 4/0/0 | 4/19 | 6/0/4 |
| PAY-02 | `decideFraudReview` | `POST /api/v1/fraud-reviews/{id}/decision` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 5/42 | 3/0/12 |
| PAY-02 | `decideRefund` | `POST /api/v1/refunds/{id}/decision` | passed | 5/0/0 | 6/0/0 | 8/0/0 | 0/0/4 | — | 4/0/0 | 15/36 | 18/0/6 |
| PAY-02 | `getFraudReview` | `GET /api/v1/fraud-reviews/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 3/19 | — |
| PAY-02 | `getPayment` | `GET /api/v1/payments/{id}` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 78/96 | — |
| PAY-02 | `getPaymentOperationsSummary` | `GET /api/v1/payments/summary` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 5/15 | — |
| PAY-02 | `getPaymentProvider` | `GET /api/v1/payment-providers/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 5/13 | — |
| PAY-02 | `getPaymentReceipt` | `GET /api/v1/payments/{id}/receipt` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 3/19 | — |
| PAY-02 | `listAvailablePaymentProviders` | `GET /api/v1/payment-providers/available` | passed | 3/0/0 | — | — | — | 4/0/0 | 1/0/0 | 53/59 | 1/0/0 |
| PAY-02 | `listFraudReviews` | `GET /api/v1/fraud-reviews` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 12/17 | 1/0/0 |
| PAY-02 | `listPaymentMethods` | `GET /api/v1/payment-methods` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 3/15 | 2/0/0 |
| PAY-02 | `listPaymentProviders` | `GET /api/v1/payment-providers` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 1/7 | 1/0/0 |
| PAY-02 | `listPayments` | `GET /api/v1/payments` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 13/21 | 1/0/0 |
| PAY-02 | `listRefunds` | `GET /api/v1/refunds` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 9/19 | 1/0/0 |
| PAY-02 | `updatePaymentProvider` | `PUT /api/v1/payment-providers/{id}` | passed | 5/0/0 | 6/0/0 | 7/0/0 | 0/0/4 | — | 4/0/0 | 2/19 | 3/0/9 |
| PRC-01 | `listPricing` | `GET /api/v1/pricing-rules` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 20/42 | 1/0/0 |
| PRC-01 | `quoteFare` | `POST /api/v1/fare-quotes` | passed | 4/0/0 | 6/0/0 | 61/0/0 | 0/0/2 | — | 7/0/0 | 12/82 | — |
| PRC-01 | `quoteFareOptions` | `POST /api/v1/fare-quotes/options` | passed | 4/0/0 | 6/0/0 | 61/0/0 | — | — | 6/0/0 | 8/27 | — |
| PRC-01 | `requestPricingApproval` | `POST /api/v1/pricing-rules/{id}/approval-requests` | passed | 5/0/0 | 6/0/0 | 74/0/0 | 0/0/4 | — | 4/0/0 | 4/21 | 3/0/18 |
| PRC-01 | `updatePricing` | `PUT /api/v1/pricing-rules/{id}` | passed | 5/0/0 | 6/0/0 | 74/0/0 | 0/0/2 | — | 4/0/0 | 2/31 | 2/0/6 |
| SAF-01 | `assignIncident` | `POST /api/v1/incidents/{id}/assignment` | passed | 5/0/0 | 6/0/0 | 6/0/0 | 0/0/4 | — | 4/0/0 | 1/11 | 3/0/6 |
| SAF-01 | `createIncident` | `POST /api/v1/incidents` | passed | 3/0/0 | 6/0/0 | 27/0/0 | 0/0/2 | — | 4/0/0 | 16/28 | 2/0/6 |
| SAF-01 | `createTripContact` | `POST /api/v1/trips/{id}/contact` | passed | 3/0/0 | 6/0/0 | 4/0/0 | 0/0/2 | — | 4/0/0 | 3/24 | 1/1/18 |
| SAF-01 | `getIncident` | `GET /api/v1/incidents/{id}` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 4/16 | — |
| SAF-01 | `getSafetySummary` | `GET /api/v1/incidents/summary` | passed | 5/0/0 | — | — | — | — | 1/0/0 | 11/17 | — |
| SAF-01 | `listIncidents` | `GET /api/v1/incidents` | passed | 5/0/0 | — | — | — | 4/0/0 | 1/0/0 | 12/18 | 1/0/0 |
| SAF-01 | `resolveIncident` | `POST /api/v1/incidents/{id}/decision` | passed | 5/0/0 | 6/0/0 | 12/0/0 | 0/0/4 | — | 4/0/0 | 7/31 | 3/0/9 |
| SAF-01 | `resolveSharedTrip` | `GET /api/v1/shared-trip` | passed | — | — | — | — | 4/0/0 | — | 9/20 | — |
| SAF-01 | `revokeShare` | `DELETE /api/v1/trips/{id}/share` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 8/14 | — |
| SAF-01 | `shareTrip` | `POST /api/v1/trips/{id}/share` | passed | 3/0/0 | — | — | 0/0/2 | — | 2/0/0 | 24/45 | — |
| TRP-01 | `bookTrip` | `POST /api/v1/trips` | passed | 4/0/0 | 6/0/0 | 76/0/0 | 0/0/2 | — | 7/0/0 | 22/53 | — |
| TRP-01 | `confirmCashReceipt` | `POST /api/v1/trips/{id}/cash-confirmation` | passed | 4/0/0 | — | — | 0/0/4 | — | 2/0/0 | 43/89 | 2/0/0 |
| TRP-01 | `getTrip` | `GET /api/v1/trips/{id}` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 44/94 | — |
| TRP-01 | `getTripStartCode` | `GET /api/v1/trips/{id}/start-code` | passed | 4/0/0 | — | — | — | — | 1/0/0 | 58/82 | — |
| TRP-01 | `listTrips` | `GET /api/v1/trips` | passed | 3/0/0 | — | — | — | 4/0/0 | 1/0/0 | 55/77 | 1/0/0 |
| TRP-01 | `transitionTrip` | `POST /api/v1/trips/{id}/actions` | passed | 3/0/0 | 6/0/0 | 14/0/0 | 0/0/4 | — | 4/0/0 | 192/386 | 6/0/12 |
| TRP-02 | `getReceipt` | `GET /api/v1/trips/{id}/receipt` | passed | 3/0/0 | — | — | — | — | 1/0/0 | 9/39 | — |
| TRP-02 | `listReceivedRatings` | `GET /api/v1/captains/me/ratings` | passed | 4/0/0 | — | — | — | 4/0/0 | 1/0/0 | 2/8 | 1/0/0 |
| TRP-02 | `quoteCancellation` | `POST /api/v1/trips/{id}/cancellation-quote` | passed | 3/0/0 | 6/0/0 | 3/0/0 | — | — | 3/0/0 | 21/56 | 2/0/0 |
| TRP-02 | `rateTrip` | `POST /api/v1/trips/{id}/rating` | passed | 3/0/0 | 6/0/0 | 13/0/0 | 0/0/2 | — | 4/0/0 | 9/54 | 4/0/12 |

## حدود الدليل وقرار القبول

- لا توجد شهادة تغطية كاملة لكل ضغطة في الشاشات الـ188 أو كل قاعدة دلالية. الحزمة تضم 26 اختبارًا ماليًا متزامنًا/عزلًا/تراجعًا، إضافة إلى التحقق الأفقي من العمليات الـ193. يلزم بعدها مصفوفة مالكية الموارد والتزامن والانتقالات والآثار الجانبية لكل عملية حساسة ببيانات صالحة.
- بصمات العمل تقارن محتوى الجداول قبل/بعد مجموعات الطلبات المرفوضة؛ تستثني foundation، audit_entries، withdrawal_audit، login_challenges، sessions، event_receipts وEF migrations. لا تثبت سلامة التدقيق أو الجلسات أو الأنظمة الخارجية أو الأثر العابر.
- لا يوجد اختبار تحمل إنتاجي أو مزود أموال فعلي أو اختبار بصري للأجهزة. لا تمثل العينات جميع الظروف الممكنة. لا يتم تخفيف التأكيدات كي يصبح CI أخضر.
- لا يدمج طلب #107 قبل حسم الفجوات والتأكد من اختبارات القبول. لا تعديلات في المنتج تمت ضمن هذه المهمة.
