# تدقيق الشاشات الـ188 وسيناريوهات الديمو الـ98

فُحص الكود عند `c866b8a` (الطلب #105) يوم 2026-12-20، بالقراءة لا بالتشغيل. هذا سجل حالة، وليس شهادة قبول.

## كيف تُقرأ الأدلة
ظهور معرّف زر أو مسار عملية داخل اختبار لا يثبت صحة الوظيفة. لذلك قُرئت التأكيدات نفسها، والدليل درجات:

1. **حي:** التطبيق بشاشته الأصلية + الخادم الحقيقي + PostgreSQL، وتأكيد على نتيجة ظاهرة.
2. **HTTP:** الخادم الحقيقي وقاعدة حقيقية، دون تطبيق.
3. **خدمة:** استدعاء الكود مباشرة. لا يثبت المسار ولا الصلاحيات ولا الترويسات.
4. **خادم وهمي:** يثبت ما يرسله التطبيق وما يعرضه فقط.
5. **ديمو:** يثبت أن الخادم قبل الخطوة وأن صفًا وُجد، ولا يتحقق من صحة القيم.

حتى الاختبار الحي تختلف قوته: اختبار المصروف يتأكد من ظهور الفئة لا المبلغ، وبعض الخطوات تتأكد من الانتقال إلى الشاشة التالية فقط.

## الخلاصة

| التصنيف | الأزرار الوظيفية (81) |
|---|---:|
| لها ضغطة في اختبار حي | 33 |
| منفذة، ومختبرة بخادم وهمي فقط | 33 |
| منفذة، ولم يوجد اختبار يضغطها | 3 |
| معطلة بإعدادات الإصدار | 11 |
| غير منفذة | 1 |

## 1. وظائف غير منفذة
**عمليات في العقد بلا مسار في الخادم (5)، ولا يستدعيها أي تطبيق:**

| العملية | الوضع الفعلي |
|---|---|
| `requestRefundApproval` | لها بديل منفذ: `createRefund` ثم `decideRefund`، ويُرفض أن يقرر طالب الاسترداد نفسه |
| `suspendRider` | لها بديل منفذ: `changeRiderAccount` |
| `requestRiderAccountApproval` و`requestCaptainAccountApproval` | تعليق الحساب يتم بشخص واحد عبر `account-actions`. **لا توجد موافقة شخص ثانٍ** |
| `requestReconciliationApproval` | اعتماد المطابقة يتم بشخص واحد عبر `decideReconciliation`. **لا توجد موافقة شخص ثانٍ** |

هل يلزم شخص ثانٍ لتعليق الحساب والمطابقة؟ هذا قرار سياسة للمالك، لا عيب مؤكد.

**سلوك غير موجود في التطبيقات** (مسجل بسببه في `every_press_answered_test.dart`):
- `rider-03`: لا يوجد سجل لآخر الوجهات.
- `rider-39`: لا شيء يفتح نبذة المحفظة.
- شاشات حالات لا يفتحها شيء، ويظهر بدلها إشعار: `rider-46` و`rider-51` و`captain-22` و`captain-42` و`control-50` و`control-51` و`control-54`.
- `control-07`: لا صفحة لمركبة كابتن واحد، ولا سجل تقييماته.

| الزر | النص | العمليات |
|---|---|---|
| `rider-46-fig-32:2582` | إعادة الاتصال | getTrip, getTripLocation |

## 2. منفذة دون اختبار حي
### لم يوجد اختبار يضغط الزر
| الزر | النص | العمليات |
|---|---|---|
| `rider-06-fig-19:2074` | تأكيد الحجز | bookTrip |
| `rider-15-fig-19:2040` | حفظ العنوان | savePlace |
| `rider-49-fig-32:2592` | إجراء بديل | requestOtp |

`rider-06` و`rider-15` يشاركان الكود المختبر في `rider-04`/`rider-05` و`rider-14`، فالخطر محصور في اختيار الفئة أو النوع الصحيح.

### مختبرة بخادم وهمي فقط
| الزر | النص | العمليات |
|---|---|---|
| `rider-05-fig-19:2066` | تأكيد الحجز | bookTrip |
| `rider-13-fig-32:2548` | حفظ | updateProfile, requestPhoneChange, confirmPhoneChange |
| `rider-16-fig-19:2042` | حفظ | savePlace |
| `rider-19-fig-19:2110` | تطبيق الرمز | checkCoupon |
| `rider-28-local-1-None-20-754` | مشاركة الرابط | getReferral |
| `rider-42-fig-32:2566` | إعادة البحث | quoteFareOptions |
| `rider-56-local-1-None-20-754` | مشاركة الفاتورة | getReceipt |
| `rider-57-local-1-None-20-754` | مشاركة الرابط | shareTrip |
| `captain-27-fig-19:2198` | إرسال البلاغ | createAttachmentUpload, completeAttachmentUpload, getAttachmentUploadState, createIncident |
| `captain-29-fig-32:2764` | تفعيل وضع العودة | setHomewardMode |
| `captain-31-fig-32:2700` | تأكيد الإلغاء | quoteCancellation, transitionTrip |
| `captain-45-fig-32:2752` | حفظ | updateProfile, requestPhoneChange, confirmPhoneChange |
| `captain-46-fig-32:2754` | إرسال | createAttachmentUpload, completeAttachmentUpload, getAttachmentUploadState, addTicketMessage |
| `captain-52-fig-32:2762` | تأكيد الرفض | rejectOffer |
| `control-05-fig-19:2228` | تأكيد إعادة التعيين | reassignTrip |
| `control-30-fig-32:2878` | حفظ قواعد التسعير | updatePricing |
| `control-31-fig-32:2880` | حفظ القواعد | updateDispatch |
| `control-33-fig-19:2400` | اعتماد التسوية | requestSettlementApproval |
| `control-35-fig-32:2884` | إنشاء الحساب | createStaff |
| `control-36-fig-32:2886` | تصدير التقرير | createExport |
| `control-37-fig-32:2888` | حفظ المنطقة | createZone, updateZone |
| `control-40-fig-19:2222` | الاتصال بالطرفين | createTripContact |
| `control-40-local-5-69-20-272` | إلغاء الرحلة — مراجعة الأحداث | quoteCancellation, transitionTrip |
| `control-42-fig-32:2968` | تسجيل قرار المراجعة | decideFraudReview |
| `control-44-fig-32:2972` | حفظ الصلاحيات | updateStaffRole, updateStaff |
| `control-52-fig-32:2902` | إعادة المحاولة | createExport |
| `control-57-fig-32:2918` | تأكيد الرفض | reviewDocument |
| `control-58-fig-32:2920` | مراجعة التعديل | updatePricing |
| `control-59-fig-32:2922` | حفظ الفئة | updateCategory |
| `control-62-fig-32:2928` | عرض النتائج | listTrips |
| `control-63-fig-32:2930` | مراجعة القرار | resolveIncident, assignIncident |
| `control-65-fig-32:2934` | عرض النتائج | listCaptains |
| `control-66-fig-32:2936` | حفظ السياسة | updateSecurityPolicy |

### عمليات خادم ناقصة الاختبار عبر HTTP

| العمليات | أقوى دليل موجود |
|---|---|
| `listExpenses` `addExpense` `deleteExpense` `getExpenseSummary` | خدمة: الملكية والحدود والتكرار (`CashRemittanceChecks`). الديمو والاختبار الحي يضيفان مصروفًا |
| `getCaptainPerformance` `getLastShift` `getTripFinancialSummary` | خدمة (`CaptainPerformanceChecks`) |
| `getSettlement` `requestSettlementApproval` `decideApproval` | خدمة (`CashConfirmationHttpTests`)، وعبر HTTP رفض غير المسجل فقط. الديمو ينفذ الطلب والقرار |
| `getFinancialDashboard` | لم يوجد طلب HTTP لمساره |
| `registerPushDevice` | خدمة (`ProviderAdapterTests`) |
| `getFraudReview` | HTTP لحالة الرفض 404 فقط، دون قراءة ناجحة |
| `listPaymentProviders` | الديمو فقط |
| `getReconciliation` (واحدة) و`listPayoutMethods` | لم يوجد اختبار |

## 3. معطلة بسبب الإعدادات
`NUQLA_PAYMENTS` و`NUQLA_PUSH` قيمتهما `false` في `infra/apps/*.example.json`، حتى يُختار مزود حقيقي. الشحن والتحويل والسحب والاسترداد مختبرة عبر HTTP بالمزود التجريبي (`ElectronicPaymentHttpTests`)، وواجهاتها بخادم وهمي، ولا مسار حي لها. لذلك لا تعمل هذه الأزرار في تطبيق مبني بإعدادات الإصدار، حتى على خادم الديمو.

| الزر | النص | العمليات |
|---|---|---|
| `rider-17-fig-19:2024` | متابعة | quoteTopUp |
| `rider-18-fig-19:2026` | تأكيد الدفع | createTopUp |
| `rider-23-fig-32:2626` | متابعة | createPayment, createTopUp, getPayment |
| `rider-25-fig-32:2554` | حفظ | updatePreferences |
| `rider-43-fig-32:2570` | إعادة المحاولة | getPayment |
| `rider-45-fig-32:2578` | عرض حالة العملية | getPayment |
| `rider-53-fig-32:2556` | مراجعة التحويل | quoteTransfer |
| `rider-55-local-1-7-20-754` | تأكيد التحويل | transferFunds |
| `captain-26-fig-32:2718` | إرسال طلب السحب | createPayoutMethod, requestWithdrawal |
| `control-34-fig-19:2404` | مراجعة الاسترداد | requestRefundApproval |
| `control-43-fig-32:2970` | اعتماد المطابقة | requestReconciliationApproval |

`rider-43` و`rider-45`: حالة الدفع مختبرة في `money_flow_test.dart`، لا الضغط على الزرين.

## 4. عمليات منفذة لا يستخدمها أي تطبيق
`listApprovals` `getApproval` `listVehicles` `quoteFare` `listCaptainLocations` `getFraudReview` `getReconciliation` `getPaymentProvider` `getTripEvents`

كل منها سطح مفتوح يحتاج اختبار صلاحيات، أو قرارًا بإزالته من العقد. لا تُحسب منها `health` (للمراقبة) و`resolveSharedTrip` (تستخدمها صفحة المشاركة على الويب).

## 5. أولوية الإغلاق
بعد دمج #105، في طلبات مستقلة، ودون تغيير الشاشات الأصلية:

1. **مال وصلاحيات:** HTTP لاعتماد التسوية (شخصان، بصمة الأمر، النسخة، نطاق المدينة)، والمصروفات والملخص المالي (ملكية الكابتن)، والمطابقة ووسائل السحب. ثم مسار حي لاعتماد التسوية وتعديل السعر والعمولة وصلاحيات الموظفين.
2. **تشغيل وسلامة:** مسار حي لإعادة التعيين، وإلغاء المشرف، وعدم الحضور، وقرار البلاغ، ورفض الوثيقة، وقواعد التوزيع، والمناطق.
3. **الدفع الإلكتروني:** مسار حي بالمزود التجريبي مع تشغيل الإعداد داخل الاختبار فقط، وتبقى إعدادات الإصدار مطفأة.
4. **الباقي:** الأزرار الثلاثة بلا ضغط، والأداء وآخر وردية، وبقية الأزرار المختبرة بخادم وهمي.
5. **الديمو:** سيناريوهات للمناطق وقواعد التوزيع، فالديمو ينشئها ولا يعدّها.

يلزم قرار المالك في: موافقة الشخص الثاني أعلاه، وسجل آخر الوجهات، والشاشات التي لا يفتحها شيء، والعمليات غير المستخدمة.

## 6. المصفوفة
الربط اجتهادي: من عمليات كل شاشة في `docs/contracts/screen-traceability.json` إلى سيناريوهات `DemoCoverage.cs`. لا يعني أن الشاشة عُرضت ببيانات السيناريو. لكل سيناريو شاشة واحدة على الأقل، و167 شاشة لها سيناريو، و21 بلا سيناريو (—).

| الشاشة | العنوان | العمليات في العقد | سيناريوهات الديمو |
|---|---|---|---|
| rider-01 | مرحباً بك | requestOtp | — |
| rider-02 | الرئيسية | getProfile, listCategories, listPlaces, quoteFareOptions, getMapContext | أماكن محفوظة |
| rider-03 | البحث عن الوجهة | searchLocations, listPlaces, getMapContext | أماكن محفوظة |
| rider-04 | اختيار الرحلة — اقتصادي | quoteFareOptions, bookTrip, getMapContext, listPaymentMethods | قبلها الكابتن، مكتملة |
| rider-05 | اختيار الرحلة — تاكسي | quoteFareOptions, bookTrip, getMapContext, listPaymentMethods | قبلها الكابتن، مكتملة |
| rider-06 | اختيار الرحلة — عائلي | quoteFareOptions, bookTrip, getMapContext, listPaymentMethods | قبلها الكابتن، مكتملة |
| rider-07 | المحفظة والدفع | getWallet, listLedgerEntries, listPaymentMethods, getPreferences | قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| rider-08 | حسابي | getProfile | — |
| rider-09 | تفاصيل الرحلة | getTrip, getTripLocation, getReceipt, getMapContext | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، عداد المسافة، أجرة إلكترونية |
| rider-10 | الإعدادات | getPreferences, updatePreferences, logout | — |
| rider-11 | تسجيل الدخول | requestOtp | — |
| rider-12 | رمز التحقق | verifyOtp | — |
| rider-13 | المعلومات الشخصية | getProfile, updateProfile, requestPhoneChange, confirmPhoneChange | غيّر رقم هاتفه |
| rider-14 | إضافة المنزل | savePlace, searchLocations | أماكن محفوظة |
| rider-15 | إضافة العمل | savePlace, searchLocations | أماكن محفوظة |
| rider-16 | إضافة مكان جديد | savePlace, searchLocations | أماكن محفوظة |
| rider-17 | شحن الرصيد | getWallet, listPaymentMethods, createTopUp, quoteTopUp | قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد، شحن ناجح، شحن فاشل، شحن ينتظر المزود |
| rider-18 | مراجعة الشحن | createTopUp, getPayment, quoteTopUp | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ |
| rider-19 | إدخال كوبون | checkCoupon | قسائم، قسائم مستخدمة، مكافأة دعوة مصروفة |
| rider-20 | تحديد الموقع | reverseGeocode, getMapContext, savePlace | أماكن محفوظة |
| rider-21 | الأماكن المحفوظة | listPlaces, deletePlace, updatePlace | أماكن محفوظة |
| rider-22 | طريقة الدفع | listPaymentMethods, getWallet | قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| rider-23 | بوابة الدفع | createPayment, getPayment, listAvailablePaymentProviders, createTopUp | أجرة إلكترونية، شحن ناجح، شحن فاشل، شحن ينتظر المزود، إكرامية، رد مبلغ، مزود موقوف |
| rider-24 | سجل المدفوعات | listPayments, listLedgerEntries | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ، قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| rider-25 | الإكرامية | createTip, getPreferences, updatePreferences | إكرامية |
| rider-26 | رحلاتي | listTrips | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-27 | العروض والقسائم | listPromotions, checkCoupon | قسائم، قسائم مستخدمة، مكافأة دعوة مصروفة |
| rider-28 | دعوة الأصدقاء | getReferral | دعوات أصدقاء، مكافأة دعوة مصروفة |
| rider-29 | نتائج البحث | searchLocations | — |
| rider-30 | تنبيه الموقع | getMapContext | — |
| captain-01 | الرئيسية — متاح | getCaptain, setAvailability, listOffers, getLastShift, getMapContext, getEarnings | نشط، موقوف، متصل الآن، مشغول الآن، غير متصل، استراحة، قبلها الكابتن، رفضها، انتهى وقتها، سبقه إليها غيره، كابتن بلغ هدف الأسبوع |
| captain-02 | طلب جديد | listOffers, acceptOffer, rejectOffer, getMapContext | قبلها الكابتن، رفضها، انتهى وقتها، سبقه إليها غيره |
| captain-03 | التوجه للراكب | getTrip, updateLocation, transitionTrip, createTripContact, getMapContext, getTripRoute | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، متصل الآن، مشغول الآن، ألغاها الراكب، ألغاها الكابتن |
| captain-04 | انتظار الراكب | getTrip, transitionTrip, createTripContact, getMapContext, getTripRoute | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن |
| captain-05 | رمز بدء الرحلة | transitionTrip | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن |
| captain-06 | الرحلة جارية | getTrip, updateLocation, transitionTrip, createTripContact, getMapContext, getTripRoute | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، متصل الآن، مشغول الآن، ألغاها الراكب، ألغاها الكابتن |
| captain-07 | إنهاء الرحلة | transitionTrip, getReceipt, confirmCashReceipt, getTripFinancialSummary | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن، عداد المسافة، أجرة إلكترونية، اكتملت ولم يُؤكد نقدها |
| captain-08 | الأرباح | getEarnings, getCaptainPerformance | كابتن بلغ هدف الأسبوع، تقييم من الراكب، تقييم سيئ |
| captain-09 | المحفظة | getWallet, listLedgerEntries | قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| captain-10 | خريطة الطلب | listOffers, updateLocation, getDemandMap, getMapContext | قبلها الكابتن، رفضها، انتهى وقتها، سبقه إليها غيره، متصل الآن، مشغول الآن |
| captain-11 | الأداء | getCaptainPerformance | تقييم من الراكب، تقييم سيئ |
| captain-12 | رحلاتي | listTrips | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| captain-13 | الحوافز والمكافآت | listIncentives | كابتن بلغ هدف الأسبوع |
| captain-14 | التسويات | listSettlements | كشوف أسبوعية، معتمدة، مرفوضة، تنتظر الشخص الثاني، عمولة محصلة |
| captain-15 | حساب الكابتن | getCaptain, getProfile | نشط، موقوف، متصل الآن |
| captain-16 | الوثائق | listDocuments | وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين |
| captain-17 | مركز الدعم | listTickets, createTicket, getSupportContact | تذكرة مفتوحة، قيد المعالجة، مغلقة |
| captain-18 | السلامة والطوارئ | createIncident, shareTrip, revokeShare, createAttachmentUpload, getSupportContact | بلاغ مفتوح، بلاغ قيد التحقيق، بلاغ محلول، استغاثة، حادث، أخرى، مشاركة الرحلة، مرفقات |
| captain-19 | سجل الإشعارات | listNotifications, readNotification | إشعارات، إشعارات مقروءة |
| captain-20 | إعدادات الكابتن | getPreferences, updatePreferences, logout | — |
| captain-21 | الحالة غير متصل | setAvailability, getLastShift | متصل الآن، مشغول الآن، غير متصل، استراحة |
| captain-22 | الإنترنت ضعيف | getTrip, getTripLocation | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| captain-23 | التسجيل | requestOtp, verifyOtp, getCaptain, listCities, registerCaptain | نشط، موقوف، متصل الآن، وثيقة معتمدة، وثيقة تنتظر |
| captain-24 | توثيق الهوية | createDocumentUpload, submitDocument, submitCaptainIdentity, completeDocumentUpload, getDocumentUploadState | وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين |
| captain-25 | بيانات المركبة | updateVehicle, listCategories | مركبة معتمدة، مركبة تنتظر، مركبة مرفوضة |
| captain-26 | طلب سحب | requestWithdrawal, listPayoutMethods, createPayoutMethod, listAvailablePaymentProviders | سحب منفذ، سحب ينتظر، سحب مرفوض، سحب فشل لدى المزود، مزود موقوف |
| captain-27 | إبلاغ عن مشكلة | createIncident, createAttachmentUpload, completeAttachmentUpload, getAttachmentUploadState | بلاغ مفتوح، بلاغ قيد التحقيق، بلاغ محلول، استغاثة، حادث، أخرى، مرفقات |
| captain-28 | تقييم الراكب | rateTrip | تقييم من الراكب، تقييم من الكابتن، تقييم سيئ |
| captain-29 | العودة للمنزل | setAvailability, setHomewardMode | متصل الآن، مشغول الآن، غير متصل، استراحة |
| control-01 | لوحة العمليات | getDashboard, listEvents | مكتملة، ملغاة، عمولة محصلة، سجل التدقيق |
| control-02 | الخريطة المباشرة | listCaptainLocations, listTrips, getFleetSnapshot, getMapContext | متصل الآن، مشغول الآن، مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، غير متصل، استراحة |
| control-03 | قائمة الرحلات | listTrips, listCities, listCategories | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| control-04 | تفاصيل الرحلة | getTrip, getMapContext, getTripRoute | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| control-05 | إعادة تعيين الكابتن | transitionTrip, listDispatchCandidates, reassignTrip, getTrip | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن، نُقلت إلى كابتن آخر |
| control-06 | إدارة الكباتن | listCaptains, getFleetManagementSummary | نشط، موقوف، متصل الآن |
| control-07 | تفاصيل الكابتن | getCaptainById, listCaptainDocuments | نشط، موقوف، متصل الآن، وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين |
| control-08 | مراجعة التوثيق | reviewDocument, reviewCaptain, listCaptainDocuments, getAttachmentAccess | وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين |
| control-09 | إدارة العملاء | listRiders, listCities | نشط، موقوف، إيقاف حتى موعد |
| control-10 | تفاصيل العميل | getRider, changeRiderAccount | نشط، موقوف، إيقاف حتى موعد |
| control-11 | إدارة المركبات | listVehicles, reviewVehicle, listCategories, getVehicleFleetSummary | مركبة معتمدة، مركبة تنتظر، مركبة مرفوضة |
| control-12 | مناطق الخدمة | listZones, listCities | — |
| control-13 | قواعد التسعير | listPricing, listCategories | تعديلات الأسعار |
| control-14 | محرك توزيع الطلبات | listDispatchRules | — |
| control-15 | التسويات المالية | listSettlements, listWithdrawals, getFinancialDashboard | كشوف أسبوعية، معتمدة، مرفوضة، تنتظر الشخص الثاني، عمولة محصلة، سحب منفذ، سحب ينتظر، سحب مرفوض، سحب فشل لدى المزود، مكتملة، ملغاة |
| control-16 | عمليات المدفوعات | listPayments, getPaymentOperationsSummary | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ |
| control-17 | طلبات الاسترداد | listRefunds | استرداد منفذ، استرداد ينتظر الشخص الثاني، استرداد مرفوض |
| control-18 | العروض والحملات | listPromotions | قسائم، قسائم مستخدمة، مكافأة دعوة مصروفة |
| control-19 | مركز الدعم | listTickets, getSupportSummary | تذكرة مفتوحة، قيد المعالجة، مغلقة |
| control-20 | مركز الأمان | listIncidents, getSafetySummary | بلاغ مفتوح، بلاغ قيد التحقيق، بلاغ محلول، استغاثة، حادث، أخرى |
| control-21 | تفاصيل بلاغ أمني | getIncident, resolveIncident, assignIncident, createTripContact | بلاغ مفتوح، بلاغ قيد التحقيق، بلاغ محلول، استغاثة، حادث، أخرى |
| control-22 | التقارير | queryReport, createExport, getReportSummary | مكتملة، ملغاة، عمولة محصلة، تقرير جاهز |
| control-23 | الموظفون والصلاحيات | listStaff, listStaffRoles | موظفون |
| control-24 | سجل التدقيق | listAudit | سجل التدقيق |
| control-25 | إعدادات النظام | listSettings, updateSetting | تعديلات الإعدادات |
| control-26 | المزيد | محلية | — |
| control-27 | التحليلات | getDashboard, queryReport, getReportSummary, getAnalyticsSummary | مكتملة، ملغاة، عمولة محصلة |
| control-28 | الإدارة المالية | listPayments, listSettlements, getReportSummary, getFinancialDashboard | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ، كشوف أسبوعية، معتمدة، مرفوضة، تنتظر الشخص الثاني، عمولة محصلة، مكتملة، ملغاة |
| control-29 | توقع الطلب | getDashboard, getDemandForecast, getAnalyticsSummary | مكتملة، ملغاة، عمولة محصلة |
| control-30 | تعديل التسعير | updatePricing, listPricing | تعديلات الأسعار |
| control-31 | تعديل التوزيع | updateDispatch, listDispatchRules | — |
| control-32 | إنشاء عرض | createPromotion, updatePromotion | قسائم، قسائم مستخدمة، مكافأة دعوة مصروفة |
| control-33 | اعتماد تسوية | decideSettlement, getCaptainById, getSettlement, requestSettlementApproval | كشوف أسبوعية، معتمدة، مرفوضة، تنتظر الشخص الثاني، عمولة محصلة، نشط، موقوف، متصل الآن |
| control-34 | رد المبلغ | createRefund, decideRefund, getTrip, requestRefundApproval | استرداد منفذ، استرداد ينتظر الشخص الثاني، استرداد مرفوض، مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| control-35 | إنشاء موظف | createStaff, listStaffRoles, listCities | موظفون |
| control-36 | تصفية التقرير | queryReport, listCities, listCategories, createExport | مكتملة، ملغاة، عمولة محصلة، تقرير جاهز |
| control-37 | إدارة المنطقة | createZone, updateZone, listCities, listZones | — |
| control-38 | تسجيل دخول الإدارة | adminLogin | — |
| rider-31 | القائمة الرئيسية | getProfile, getWallet | قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| rider-32 | البحث عن كابتن | getTrip, getTripLocation | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-33 | الكابتن في الطريق | getTrip, getTripLocation, createTripContact, shareTrip, transitionTrip, getTripRoute | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، مشاركة الرحلة، ألغاها الراكب، ألغاها الكابتن |
| rider-34 | الكابتن وصل | getTrip, getTripLocation, createTripContact, shareTrip, getTripStartCode, getTripRoute | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، مشاركة الرحلة |
| rider-35 | رمز بدء الرحلة | getTripStartCode | جارية الآن |
| rider-36 | الرحلة جارية | getTrip, getTripLocation, createTripContact, shareTrip, getTripRoute | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، مشاركة الرحلة |
| rider-37 | تقييم الرحلة | rateTrip, getTrip, createTip | تقييم من الراكب، تقييم من الكابتن، تقييم سيئ، مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، إكرامية |
| rider-38 | إلغاء الحجز | transitionTrip, quoteCancellation | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن |
| rider-39 | نبذة عن المحفظة | getWallet | قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| rider-40 | قسائمك — فارغة | listPromotions | قسائم، قسائم مستخدمة، مكافأة دعوة مصروفة |
| rider-41 | الدعم والسلامة | createIncident, listTickets, createAttachmentUpload, getSupportContact | بلاغ مفتوح، بلاغ قيد التحقيق، بلاغ محلول، استغاثة، حادث، أخرى، تذكرة مفتوحة، قيد المعالجة، مغلقة، مرفقات |
| captain-30 | تفاصيل رحلة سابقة | getTrip, getReceipt, getTripFinancialSummary | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، عداد المسافة، أجرة إلكترونية |
| captain-31 | تأكيد عدم حضور الراكب | transitionTrip, quoteCancellation | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن |
| captain-32 | تفاصيل التسوية | getSettlement | كشوف أسبوعية، معتمدة، مرفوضة، تنتظر الشخص الثاني، عمولة محصلة |
| captain-33 | المصروفات | listExpenses, addExpense | مصروفات |
| captain-34 | تحديث الوثيقة | createDocumentUpload, submitDocument, createAttachmentUpload, completeDocumentUpload, getDocumentUploadState | وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين، مرفقات |
| captain-35 | تفاصيل تذكرة الدعم | getTicket, addTicketMessage, getAttachmentAccess | تذكرة مفتوحة، قيد المعالجة، مغلقة |
| control-39 | مراجعة تعليق حساب | getRider, suspendRider, changeCaptainAccount, changeRiderAccount, getCaptainById, requestCaptainAccountApproval, requestRiderAccountApproval | نشط، موقوف، إيقاف حتى موعد، متصل الآن |
| control-40 | إدارة حالة الرحلة | transitionTrip, getTripEvents, createTripContact, quoteCancellation, reassignTrip | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن، سجل التدقيق، نُقلت إلى كابتن آخر |
| control-41 | تفاصيل التذكرة | getTicket, addTicketMessage, updateTicket, getAttachmentAccess, getTrip | تذكرة مفتوحة، قيد المعالجة، مغلقة، مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| control-42 | مراجعة عملية مشبوهة | getFraudReview, decideFraudReview, listFraudReviews | محاولات شحن فاشلة، دفع مكرر، تحويل سريع، سحب غير معتاد، محفظة سحب مشتركة، رحلات متكررة لشخصين، تنتظر، سليمة، مؤكدة |
| control-43 | تفاصيل المطابقة المالية | listReconciliations, getReconciliation, decideReconciliation, requestReconciliationApproval | مطابقة معتمدة، مطابقة تنتظر |
| control-44 | الصلاحيات الدقيقة | listStaff, updateStaff, listStaffRoles, updateStaffRole | موظفون |
| control-45 | تقرير الرحلات التفصيلي | queryReport, getReportSummary, getTripReport | مكتملة، ملغاة، عمولة محصلة |
| control-46 | تقرير الإيرادات التفصيلي | queryReport, getReportSummary, getRevenueReport | مكتملة، ملغاة، عمولة محصلة |
| control-47 | حالة النظام | systemStatus | — |
| control-48 | اعتماد إجراء حساس | listApprovals, decideApproval, getApproval | تنتظر الشخص الثاني، طلب ينتظر شخصًا ثانيًا |
| rider-42 | لا توجد سيارات | quoteFareOptions, getTrip | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-43 | فشل الدفع | getPayment | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ |
| rider-44 | نجاح الدفع | getPayment, getPaymentReceipt | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ |
| rider-45 | دفع قيد المعالجة | getPayment | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ |
| rider-46 | انقطاع الإنترنت | getTrip, getTripLocation | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-47 | لا توجد أماكن محفوظة | listPlaces | أماكن محفوظة |
| rider-48 | لا توجد رحلات | listTrips | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-49 | رمز تحقق غير صحيح | verifyOtp, requestOtp | — |
| rider-50 | تأكيد إلغاء الرحلة | transitionTrip | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن |
| rider-51 | لا توجد نتائج | searchLocations | — |
| captain-36 | قيد مراجعة التسجيل | getCaptain, listDocuments | نشط، موقوف، متصل الآن، وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين |
| captain-37 | وثيقة مرفوضة | listDocuments | وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين |
| captain-38 | انتهت مهلة الطلب | listOffers | قبلها الكابتن، رفضها، انتهى وقتها، سبقه إليها غيره |
| captain-39 | سحب قيد المعالجة | listWithdrawals, getWithdrawal | سحب منفذ، سحب ينتظر، سحب مرفوض، سحب فشل لدى المزود |
| captain-40 | سحب ناجح | listWithdrawals, getWithdrawal | سحب منفذ، سحب ينتظر، سحب مرفوض، سحب فشل لدى المزود |
| captain-41 | سحب مرفوض | listWithdrawals, getWithdrawal, listPayoutMethods, updatePayoutMethod | سحب منفذ، سحب ينتظر، سحب مرفوض، سحب فشل لدى المزود |
| captain-42 | رفض بدء الرحلة | transitionTrip | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده، ألغاها الراكب، ألغاها الكابتن |
| captain-43 | استراحة الكابتن | setAvailability | متصل الآن، مشغول الآن، غير متصل، استراحة |
| control-49 | تم حفظ الإعدادات | listSettings | تعديلات الإعدادات |
| control-50 | صلاحية غير كافية | محلية | — |
| control-51 | تعارض تعديل | محلية | — |
| control-52 | فشل التصدير | getExport, createExport | تقرير جاهز |
| control-53 | التصدير جاهز | getExport | تقرير جاهز |
| control-54 | لا توجد نتائج | محلية | — |
| control-55 | اعتماد ناجح | listApprovals | تنتظر الشخص الثاني، طلب ينتظر شخصًا ثانيًا |
| control-56 | عملية مالية معلقة | getPayment, listRefunds | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ، استرداد منفذ، استرداد ينتظر الشخص الثاني، استرداد مرفوض |
| rider-52 | حذف الحساب | requestDeletion, requestDeletionChallenge, getWallet | طلب حذف الحساب، قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| rider-53 | تحويل الرصيد | transferFunds, quoteTransfer | قيد تحويل |
| rider-54 | تذكرة دعم | createTicket, createAttachmentUpload, listTrips, getTrip, completeAttachmentUpload, getAttachmentUploadState | تذكرة مفتوحة، قيد المعالجة، مغلقة، مرفقات، مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-55 | تأكيد تحويل الرصيد | transferFunds, quoteTransfer | قيد تحويل |
| captain-44 | تسجيل الدخول | requestOtp, verifyOtp | — |
| captain-45 | البيانات الشخصية | getProfile, updateProfile, requestPhoneChange, confirmPhoneChange | غيّر رقم هاتفه |
| captain-46 | رسالة للدعم | createTicket, addTicketMessage, createAttachmentUpload, completeAttachmentUpload, getAttachmentUploadState | تذكرة مفتوحة، قيد المعالجة، مغلقة، مرفقات |
| captain-47 | إعدادات الاستراحة | setAvailability | متصل الآن، مشغول الآن، غير متصل، استراحة |
| control-57 | رفض التوثيق | reviewDocument, listCaptainDocuments, getCaptainById | وثيقة معتمدة، وثيقة مرفوضة، وثيقة تنتظر، وثيقة تنتهي خلال أسبوعين، نشط، موقوف، متصل الآن |
| control-58 | تعديل العمولة | updatePricing, listCities, listZones, listCategories | تعديلات الأسعار |
| control-59 | إدارة فئة المركبات | listCategories, updateCategory | مركبة معتمدة، مركبة تنتظر، مركبة مرفوضة |
| control-60 | إرسال إشعار | sendNotification, listCities, previewNotification | إشعار جماعي |
| control-61 | مراجعة الإشعار | listNotifications, previewNotification, sendNotification | إشعارات، إشعارات مقروءة، إشعار جماعي |
| control-62 | فلترة الرحلات | listTrips, listCities, listCategories | مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| control-63 | قرار أمني | resolveIncident, assignIncident | بلاغ مفتوح، بلاغ قيد التحقيق، بلاغ محلول، استغاثة، حادث، أخرى |
| control-64 | إدارة تذكرة | getTicket, closeTicket, updateTicket | تذكرة مفتوحة، قيد المعالجة، مغلقة |
| control-65 | تصفية الكباتن | listCaptains, listCities, listCategories | نشط، موقوف، متصل الآن |
| control-66 | إعدادات الأمان | listSettings, updateSetting, getSecurityPolicy, updateSecurityPolicy | تعديلات الإعدادات |
| rider-56 | فاتورة الرحلة | getReceipt, getTrip | مكتملة، عداد المسافة، أجرة إلكترونية، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-57 | مشاركة الرحلة | shareTrip, revokeShare, getTrip | مشاركة الرحلة، مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| rider-58 | الإشعارات | listNotifications, readNotification | إشعارات، إشعارات مقروءة |
| rider-59 | تذاكر الدعم | listTickets, getTicket | تذكرة مفتوحة، قيد المعالجة، مغلقة |
| rider-60 | إيصال الشحن | getPayment, listLedgerEntries, getPaymentReceipt | شحن ناجح، شحن فاشل، شحن ينتظر المزود، أجرة إلكترونية، إكرامية، رد مبلغ، قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| captain-48 | سجل المحفظة | listLedgerEntries | قيد شحن، قيد تحويل، قيد دفع، قيد أرباح، حجز لسحب، فك حجز، صرف، استرداد |
| captain-49 | كشف المصروفات | listExpenses, getExpenseSummary | مصروفات |
| captain-50 | تقييمات الركاب | listReceivedRatings | تقييم من الراكب، تقييم سيئ |
| captain-51 | طلبات السحب | listWithdrawals, getWithdrawal | سحب منفذ، سحب ينتظر، سحب مرفوض، سحب فشل لدى المزود |
| captain-52 | أسباب رفض الطلب | rejectOffer | رفضها |
| control-67 | قائمة الكباتن النشطين | listCaptainLocations, listCaptains | متصل الآن، مشغول الآن، نشط، موقوف |
| control-68 | طلبات تسجيل الكباتن | listCaptains, reviewCaptain, listCaptainDocuments | نشط، موقوف، متصل الآن، وثيقة معتمدة، وثيقة تنتظر، وثيقة مرفوضة، وثيقة تنتهي خلال أسبوعين |
| control-69 | قائمة الأحداث | listEvents, getTripEvents, getTrip | سجل التدقيق، نُقلت إلى كابتن آخر، مكتملة، ملغاة، لم يحضر الراكب، جارية الآن، في الطريق إلى الراكب أو عنده |
| control-70 | مستحقات الكابتن | listSettlements, getSettlement | كشوف أسبوعية، معتمدة، مرفوضة، تنتظر الشخص الثاني، عمولة محصلة |
| control-71 | تقرير الكباتن | queryReport, getReportSummary, getCaptainReport | مكتملة، ملغاة، عمولة محصلة |
| control-72 | تقرير العملاء | queryReport, getReportSummary, getRiderReport | مكتملة، ملغاة، عمولة محصلة |
| control-73 | تقرير المدفوعات | queryReport, getReportSummary, getPaymentReport | مكتملة، ملغاة، عمولة محصلة |
| control-74 | مراجعة مزود الدفع | listPaymentProviders, getPaymentProvider, updatePaymentProvider | مزود موقوف |
| control-75 | مراجعة سجل التدقيق | listAudit, getAuditDetail | سجل التدقيق |
| captain-53 | مركز الكابتن | getCaptain, getEarnings | نشط، موقوف، متصل الآن، كابتن بلغ هدف الأسبوع |
