# تقرير تدقيق العمليات المالية — 20 ديسمبر 2026

## النتيجة المثبتة

أضيفت **26 حالة اختبار خصومية** وشُغلت على **GitHub Actions** باستخدام مسار HTTP الحقيقي للتطبيق وPostgreSQL 17. نتيجة النسخة المرجعية من main: **23 ناجحًا و3 فاشلة، دون تخطٍ**. نتيجة نسخة إصلاح نطاق المدينة: **26 ناجحًا من 26، دون تخطٍ**.

الفشل يثبت **عيب صلاحيات واحدًا بثلاثة مسارات**: موظف مخوّل للمطابقات، لكنه مقيد بمدينة أخرى، يستطيع عرض القائمة وقراءة مطابقة واعتمادها خارج نطاق مدينته. لم تثبت الاختبارات خسارة أموال أو خصمًا مكررًا. هذه الحزمة تأهيل مالي محدد، وليست شهادة اكتمال جميع وظائف المشروع أو الشاشات الـ188.

## الأدلة والإصدارات

| العنصر | القيمة |
|---|---|
| القضية | [#106](https://github.com/ameenalqershi/nuqla/issues/106) |
| طلب الاختبارات والتقرير | [#107](https://github.com/ameenalqershi/nuqla/pull/107) — مسودة للمراجعة |
| إصلاح الإنتاج الذي اختُبر | [#108](https://github.com/ameenalqershi/nuqla/pull/108) — عمل الوكيل الآخر |
| التشغيل النهائي | [50578415616](https://github.com/ameenalqershi/nuqla/actions/runs/50578415616) |
| مصدر الاختبارات في المقارنة | `5b17f56b83a8d7a076ea3fa115fb0db114bf8301` |
| main المرجعي | `85419a5193a83ab2b1d25b0fe9cb946ef6ad005f` |
| نسخة الإصلاح المختبرة | `5326b8e202b2754081f5c59bdb88b85c5ef6cf8b` |
| وظيفة المرجع | [156065934234](https://github.com/ameenalqershi/nuqla/actions/runs/50578415616/job/156065934234) — 23 نجاحًا، 3 فشل |
| وظيفة الإصلاح | [156065934250](https://github.com/ameenalqershi/nuqla/actions/runs/50578415616/job/156065934250) — 26 نجاحًا |
| حزم الدليل | `financial-released-main-1` و`financial-proposed-city-scope-fix-1`؛ تحتوي TRX ومعرّفي إنتاج/اختبارات |
| الاحتفاظ بالآثار | 30 يومًا وفق إعداد workflow؛ تبقى هذه الوثيقة والكود في Git |

استُخرجت الأعداد من ملفات TRX المحملة من التشغيل، لا من وصف الوكيل. إجمالي المقارنة 52 تنفيذًا للحالات الـ26 نفسها. كلا الجانبين يشغّل الاختبارات ذاتها؛ يختلف فقط معرّف كود الإنتاج. آخر تحقق أثناء إعداد التقرير: main ما زال عند المرجع أعلاه، وPR #108 مفتوح. رأس #108 اللاحق `f5fb998e099f6226d513a31b7732e7137ff68a5e` يضيف تعديلات Flutter؛ لا تشمل شهادة الاختبار هذا الرأس الكامل، وإنما النسخة المثبتة في الجدول.

## العيب المالي المثبت

**FIN-SCOPE-01 — تجاوز نطاق المدينة في المطابقات المالية.** تقدير الأولوية: مرتفعة، بسبب كشف بيانات مالية وقبول إجراء إداري خارج النطاق الممنوح. يتطلب الاستغلال حساب موظف لديه صلاحية العملية لكنه مقيد بمدينة مختلفة؛ ليس اختبار وصول مجهول.

مرجع التوقع هو سياسة ربط صلاحية الموظف بنطاق المورد في `docs/architecture/overview.md` وتنفيذ `StaffScope`، مع مقارنة إيجابية للموظف المخول داخل المدينة.

| المسار | المتوقع | ما حدث على main | نسخة الإصلاح |
|---|---|---|---|
| `GET /api/v1/reconciliations` | قائمة خالية لهذا الموظف، مع ظهور السجل لموظف المدينة الصحيحة | أعادت مطابقة مدينة أخرى | نجح |
| `GET /api/v1/reconciliations/{id}` | 404 خارج النطاق | 200؛ حالة matched؛ الإصدار 1 | نجح |
| `POST /api/v1/reconciliations/{id}/decision`، approve | 404 خارج النطاق | 200؛ حالة approved؛ الإصدار 2 | نجح |

البيانات اصطناعية: سجل شحن بمقدار 500000 وحدة صغرى YER، ومزود sandbox. عودة approved تثبت قبول الاعتماد غير المخوّل؛ لا تعني أن الاختبار أثبت تحويلًا خارجيًا أو خسارة مالية. نطاق إعادة الإنتاج هنا مطابقات الشحن؛ لا نعمم إثبات الفشل على كل صنف آخر من السجلات.

أصل المعالجة المقارنة: إصلاح الوكيل الآخر في PR #108 يطبق تصفية نطاق الموظف على القائمة والقراءة والاعتماد. لم أغير كود الإنتاج في PR #107 ولم أنسب هذا الإصلاح إلى حزمة الاختبارات.

## آلية الاختبار

- TestServer يستضيف مسار API الفعلي والمصادقة والخدمات وEF Core؛ النقل HTTP داخل العملية وليس اتصال شبكة إلى خادم منشور.
- PostgreSQL حقيقي مع تطبيق migrations وقاعدة اختبار مستقلة لكل حالة، ثم تنظيفها. لا تُستخدم قاعدة الإنتاج.
- هوية وبيانات رحلات وتعرفة ومناطق اصطناعية. تأسيس رصيد الكابتن يتم مباشرة في تجهيز الاختبار، وتمويل الراكب محل الاختبار يمر بواجهة الشحن.
- يتم فحص الأرصدة المتاحة والمحجوزة وعدد ومبالغ القيود، وليس رمز HTTP وحده.
- طلبات متزامنة مستقلة تبدأ ببوابة مشتركة. التزامن محدود (2–8 طلبات في الحالة)، وليس اختبار حمل طويلًا أو برهانًا لجميع الجداول الزمنية.
- مزود الدفع خارجي مضبوط في حدود الاختبار: sandbox أو IPaymentGateway متحكم به لمحاكاة التعطل واختلاف المبلغ والاستعادة. لا اتصال بمزود أموال حقيقي.
- حقن فشل التخزين يتم بمشغل PostgreSQL داخل قاعدة الاختبار فقط بين الخصم وإضافة أرباح الكابتن؛ يُتحقق من التراجع الكامل ثم نجاح إعادة المحاولة بالمفتاح نفسه.
- لا تعديل للتصميم أو التطبيقات أو العقود أو منطق الإنتاج.
- وفق قرار المالك: **لا اشتراط موظف ثان لاعتماد المطابقة**. الاختبار الإيجابي يثبت أن الموظف المخوّل داخل المدينة يقرأ ويعتمد ويعيد الطلب بنجاح بمفرده. وجود هويتين في اختبار تزامن الاسترداد مجرد إعداد لذلك السيناريو، وليس إضافة متطلب سياسة.

## مصفوفة الحالات

النتائج أدناه مولدة من TRX النهائي. «الإصلاح» يعني المرجع المثبت أعلاه فقط.

| # | اسم الاختبار الدقيق | main | الإصلاح |
|---|---|---|---|
| 1 | `Another_rider_cannot_redeem_a_quote_or_read_a_payment` | ناجح | ناجح |
| 2 | `Cash_and_wallet_race_can_settle_the_trip_only_once` | ناجح | ناجح |
| 3 | `City_scoped_staff_cannot_approve_another_city_reconciliation` | فاشل | ناجح |
| 4 | `City_scoped_staff_cannot_read_another_city_reconciliation` | فاشل | ناجح |
| 5 | `Competing_withdrawals_create_one_hold_and_rejection_replay_releases_once` | ناجح | ناجح |
| 6 | `Concurrent_distinct_transfers_cannot_overspend_and_loser_rolls_back` | ناجح | ناجح |
| 7 | `Concurrent_partial_refunds_cannot_reserve_more_than_paid` | ناجح | ناجح |
| 8 | `Concurrent_provider_completion_credits_topup_exactly_once` | ناجح | ناجح |
| 9 | `Concurrent_refund_decision_replay_credits_once` | ناجح | ناجح |
| 10 | `Concurrent_withdrawal_replay_holds_money_once` | ناجح | ناجح |
| 11 | `Database_failure_between_debit_and_earning_rolls_back_and_same_key_can_retry` | ناجح | ناجح |
| 12 | `Expired_quote_cannot_move_money` | ناجح | ناجح |
| 13 | `Failed_and_expired_topups_never_credit_wallet` | ناجح | ناجح |
| 14 | `Invalid_topup_amounts_are_rejected_without_creating_quotes` | ناجح | ناجح |
| 15 | `Provider_amount_mismatch_is_quarantined_without_credit_or_approval` | ناجح | ناجح |
| 16 | `Provider_outage_keeps_payment_pending_then_recovery_credits_once` | ناجح | ناجح |
| 17 | `Provider_payout_failure_releases_exact_hold_once_under_concurrent_reads` | ناجح | ناجح |
| 18 | `Recipient_suspended_after_quote_cannot_receive_money` | ناجح | ناجح |
| 19 | `Reconciliation_list_contains_own_city_but_excludes_other_city` | فاشل | ناجح |
| 20 | `Same_city_staff_can_read_and_approve_without_a_second_employee` | ناجح | ناجح |
| 21 | `Same_key_with_different_transfer_payload_is_rejected_without_second_debit` | ناجح | ناجح |
| 22 | `Successful_payout_consumes_hold_exactly_once_after_worker_retries` | ناجح | ناجح |
| 23 | `Switched_off_provider_blocks_new_money_but_completes_existing_order` | ناجح | ناجح |
| 24 | `Transfer_replayed_concurrently_has_one_receipt_and_one_posting` | ناجح | ناجح |
| 25 | `Withdrawal_owner_and_staff_city_scope_are_enforced` | ناجح | ناجح |
| 26 | `Wrong_fare_and_foreign_trip_cannot_debit_wallet` | ناجح | ناجح |

## تاريخ التحقق

1. تشغيل تجهيز أولي كشف خطأ في بناء FareQuotePresentation داخل fixture. صُحح ترتيب التجهيز في الاختبارات؛ لا يُصنف ذلك عيب منتج.
2. تشغيل GitHub [50577978037](https://github.com/ameenalqershi/nuqla/actions/runs/50577978037)، على فرع الاختبارات عند `8ad8264`: في وظيفة backend نجح 4685 اختبار وحدة؛ اختبارات التكامل 644 ناجحًا و2 فاشلة من 646، دون تخطٍ. الفشلان هما قراءة/اعتماد المطابقة خارج نطاق المدينة. هذه أرقام تشغيل الفرع آنذاك، وليست إعادة كاملة للمجموعة على نسخة الإصلاح.
3. المقارنة المستقلة [50578120551](https://github.com/ameenalqershi/nuqla/actions/runs/50578120551): 24 حالة؛ main = 22 نجاحًا و2 فشل؛ الإصلاح = 24 نجاحًا.
4. أضيف اختبار القائمة واختبار الاعتماد الإيجابي بموظف واحد. المقارنة النهائية [50578415616](https://github.com/ameenalqershi/nuqla/actions/runs/50578415616): main = 23 نجاحًا و3 فشل؛ الإصلاح = 26 نجاحًا.
5. بعد توجيه المالك، أوقفت عمليات الاختبار المحلية التابعة لهذه المهمة، ونُفذت التحققات اللاحقة على GitHub. أُلغيت بعض تشغيلات CI المكررة التابعة لفرع هذه المهمة لتجنب تكرار الحمل؛ لا تُعرض الإلغاءات كنجاح ولا تعني استيفاء جميع بوابات الدمج. لم أوقف عمليات الوكيل الآخر.

## إعادة التشغيل على GitHub

Workflow: `.github/workflows/financial-adversarial.yml`؛ يعمل عند تعديل حزمة الاختبارات أو workflow على فرع `test/finance-adversarial-20261220`. له جانبان بمراجع إنتاج ثابتة. تُنسخ ملفات الاختبارات فقط إلى كل نسخة منتج، وتُحفظ الأدلة حتى عند الفشل.

الأمر الذي ينفذه GitHub runner بعد إعداد .NET 10 وPostgreSQL:

```sh
dotnet test backend/tests/Nuqla.IntegrationTests/Nuqla.IntegrationTests.csproj \
  --configuration Release \
  --filter FullyQualifiedName~AdversarialFinance \
  --logger "trx;LogFileName=financial.trx" \
  --results-directory ../results
```

لإعادة التشغيل من الطرفية دون تنفيذ اختبارات على VPS:

```sh
gh run rerun 50578415616 --repo ameenalqershi/nuqla
gh run watch 50578415616 --repo ameenalqershi/nuqla
```

المقارنة التاريخية ستبقى حمراء في جانب main المثبت إلى أن يتغير مرجع المقارنة عمدًا؛ هذا دليل عيب، لا خطأ يُخفى بـcontinue-on-error أو تخفيف التأكيدات. الاختبارات نفسها ستعمل أيضًا ضمن CI الاعتيادي بعد دمجها.

## حدود القبول والتسليم

- لا تشمل هذه الحزمة التشغيل عبر واجهات Flutter أو الـ188 شاشة، جميع العمليات الحرجة، مزود دفع إنتاجي، انقطاع شبكة فعلي، إعادة تشغيل عملية أثناء معاملة، اختبارات تحمل ممتدة، أو كل احتمالات التعارض.
- نجاح اختبارات الخلل/التراجع لا يثبت خلو المشروع كله من العيوب؛ ولم يُحسب «نسبة اكتمال المشروع» من 26 حالة منتقاة.
- لم أشغّل المجموعة الكاملة أو فحوص التطبيقات على نسخة الإصلاح ضمن المقارنة النهائية؛ يلزم تأهيل PR #108 المعتاد قبل دمجه.
- PR #107 مسودة تحتوي اختبارات وتقريرًا وworkflow فقط. لا يغير السياسة المالية، ولا يُدمج على main المعيب لمجرد تسجيل الاختبارات.
- الخطوة التالية للمشرف: تأهيل ودمج إصلاح نطاق المدينة ضمن مساره، ثم تحديث فرع الاختبارات من main المصحح وتشغيل CI المعتاد على GitHub قبل دمج #107. تبقى القضية #106 مفتوحة حتى تلك الخطوة، مع الحفاظ على حجز الوكيل `codex-finance-adversarial-20261220` لتجنب تضارب التعديلات.
