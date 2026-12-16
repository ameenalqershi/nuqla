# مفاتيح نقلة وكيف تحصل عليها

هذا الدليل يشرح كل مفتاح يحتاجه المشروع. لا تكتب أي مفتاح حقيقي هنا ولا في أي ملف محفوظ في Git.

| أين تضع المفاتيح | الملف الذي تنسخه |
|---|---|
| الخادم | انسخ `infra/docker/.env.example` إلى `infra/docker/.env` |
| تطبيق الراكب | انسخ `infra/apps/rider.example.json` إلى مكان خاص خارج المشروع |
| تطبيق الكابتن | انسخ `infra/apps/captain.example.json` بالطريقة نفسها |
| تطبيق التحكم | انسخ `infra/apps/control.example.json` بالطريقة نفسها |

ملف `.env` مستبعد من Git تلقائيًا.

## 1. مفاتيح تولّدها بنفسك

نفّذ الأمر مرة واحدة لكل مفتاح، واحتفظ بنسخة آمنة. لا تغيّر المفاتيح الثلاثة الأخيرة بعد الإطلاق.

| المفتاح | الأمر |
|---|---|
| `NUQLA_POSTGRES_PASSWORD` | `openssl rand -hex 24` |
| `Identity__OtpHashKey` | `openssl rand -hex 32` |
| `CashCycle__StartCodeSecret` | `openssl rand -base64 32` |
| `Identity__NationalNumberKey` (يمنع تسجيل كابتن مرتين بالرقم الوطني نفسه) | `openssl rand -hex 32` |

## 2. الخادم والنطاق

- `NUQLA_API_DOMAIN`: نطاق مثل `api.example.com` يشير سجل DNS الخاص به إلى خادمك. شهادة HTTPS تصدر تلقائيًا.
- الخادم: Linux مع Docker، وذاكرة 4 جيجابايت على الأقل لأن فاحص الفيروسات ClamAV يحتاج وحده نحو 3 منها.

## 3. الرسائل القصيرة (Twilio)

من [console.twilio.com](https://console.twilio.com):

| المفتاح | مكانه |
|---|---|
| `Sms__Twilio__AccountSid` | الصفحة الرئيسية، يبدأ بـ `AC` |
| `Sms__Twilio__AuthToken` | الصفحة الرئيسية |
| `Sms__Twilio__Sender` | رقم Twilio، أو اسم مرسل معتمد، أو معرّف Messaging Service يبدأ بـ `MG` |

فعّل اليمن في إعدادات Messaging ← Geo permissions، ثم جرّب الإرسال إلى رقم حقيقي من كل شبكة يمنية قبل الإطلاق. وصول الرسائل إلى الشبكات اليمنية لم يُختبر بعد.

**لتغيير الشركة لاحقًا:** أضف صنفًا يطبّق `IOtpSender` بجانب `TwilioOtpSender.cs`، ثم اسمه في `MessagingComposition.AddOtpSender`. لا يتغير شيء آخر.

## 4. خرائط Google

من [console.cloud.google.com](https://console.cloud.google.com)، أنشئ مشروعًا وفعّل الفوترة، ثم أنشئ **ثلاثة مفاتيح منفصلة**:

| المفتاح | الخدمات المطلوبة | التقييد |
|---|---|---|
| `Maps__GoogleApiKey` (الخادم) | Places API (New) وGeocoding API وRoutes API | عنوان IP لخادمك |
| `NUQLA_RIDER_MAPS_KEY` (بناء الراكب) | Maps SDK for Android | اسم حزمة الراكب وبصمة SHA-1 |
| `NUQLA_CAPTAIN_MAPS_KEY` (بناء الكابتن) | Maps SDK for Android | اسم حزمة الكابتن وبصمة SHA-1 |

المفتاحان الأخيران متغيرا بيئة وقت بناء التطبيق، وليسا في ملفات JSON. الخريطة داخل التطبيق تعمل حاليًا على Android فقط.

## 5. تخزين صور الوثائق

أي خدمة متوافقة مع S3، مثل Cloudflare R2 أو AWS S3. أنشئ حاوية **خاصة** (بلا وصول عام) ومفتاحًا محصورًا بها بصلاحية القراءة والكتابة.

| المفتاح | مثال R2 | مثال AWS |
|---|---|---|
| `Storage__Endpoint` | `https://<account>.r2.cloudflarestorage.com` | `https://s3.eu-central-1.amazonaws.com` |
| `Storage__Region` | `auto` | `eu-central-1` |
| `Storage__Bucket` | اسم الحاوية | اسم الحاوية |
| `Storage__AccessKeyId` و`Storage__SecretAccessKey` | من R2 ← API tokens | من IAM |

أضف قاعدة تحذف المسار `incoming/` بعد يوم واحد. لا تحذف المسار `verified/` لأنه يحوي الوثائق المقبولة.

## 6. الإشعارات (Firebase)

من [console.firebase.google.com](https://console.firebase.google.com)، أنشئ مشروعًا وأضف إليه تطبيق الراكب وتطبيق الكابتن.

**للخادم:** من Project settings ← Service accounts، أنشئ مفتاحًا خاصًا ونزّل ملف JSON إلى الخادم:

- `NUQLA_FIREBASE_SERVICE_ACCOUNT`: المسار الكامل للملف. اجعله مقروءًا لمستخدم الحاوية: `chown 1654 <الملف> && chmod 400 <الملف>`.
- `Push__Enabled=true`

**للتطبيقات:** من Project settings ← General، ضع القيم في ملف JSON الخاص بكل تطبيق، ثم اجعل `NUQLA_PUSH` بقيمة `true`:

`NUQLA_FIREBASE_PROJECT_ID` و`NUQLA_FIREBASE_SENDER_ID` و`NUQLA_FIREBASE_ANDROID_API_KEY` و`NUQLA_FIREBASE_ANDROID_APP_ID`، ومثلها لـ iOS.

ما يصل إلى الهاتف عند تفعيلها: للراكب العثور على كابتن ووصوله وتغييره وانتهاء الرحلة وإلغاؤها، وللكابتن الطلب الجديد وإلغاء الرحلة أو نقلها، ورد الدعم. النصوص ثابتة ولا تحمل أسماء أو أماكن أو أرقامًا. ومن دون Firebase تبقى هذه الإشعارات في صفحة الإشعارات داخل التطبيق، عدا الطلب الجديد فيظهر للكابتن في شاشة الطلبات وهو داخل التطبيق فقط.

إشعارات iOS تحتاج أيضًا حساب Apple Developer، ومفتاح APNs مرفوعًا إلى Firebase، وتفعيل Push Notifications في Xcode.

## 7. توقيع التطبيقات والمتاجر

- Google Play: حساب مطوّر ومفتاح توقيع (keystore). البناء الحالي موقّع بمفتاح التجربة، ولا يصلح للنشر.
- App Store: حساب Apple Developer.

- الدعم: ضع الرقم الذي يتصل به الركاب والكباتن في `Support__Phone` بالصيغة الدولية، مثل `+967...`. إن تركته فارغًا يبقى فتح التذاكر متاحًا دون اتصال. التذاكر تصل إلى موظفي الدعم في مدينة الرحلة أو الكابتن، وبلاغات الطوارئ تظهر أولًا. **لا يصل تنبيه للموظف عند وصول بلاغ جديد**، فيجب أن تبقى شاشة الدعم متابَعة.

## 8. قبل التشغيل الأول

1. راجع `infra/docker/policy.env`. **كل القيم فيه مقترحة**: مدة العرض، ومسافة الوصول، ومدة انتظار الراكب، والوثائق المطلوبة، وغيرها.
2. بعد موافقتك عليها اجعل `CashCycle__ProductionApproved=true`. الخادم يرفض العمل قبل ذلك، ويذكر اسم أي مفتاح أساسي ناقص.
3. راجع `infra/docker/catalog.json`: فئات المركبات والأسعار وحدود منطقة الخدمة. القيم **مقترحة**؛ أسعار الفئة الاقتصادية وسعرا البداية للتاكسي والعائلي من التصميم، وبقية أسعارهما وحدود صنعاء تقديرية. اجعل `"approved": true` بعد موافقتك.
4. شغّل الخادم من مجلد `infra/docker`:

       docker compose -f compose.production.yaml up -d --build

5. أدخل الفئات والأسعار والمنطقة، ولا تُقبل أي رحلة قبل ذلك:

       docker compose -f compose.production.yaml run --rm catalog

   لتغيير سعر لاحقًا عدّل الملف وأعد الأمر نفسه. تبقى الرحلات القائمة على سعرها القديم. لإيقاف فئة أو سعر اجعل `"enabled": false` ولا تحذف السطر. نفّذ تعديل الفئات في وقت هادئ، لأن الرحلات التي لم تُسند بعد مرتبطة بنسخة الفئة القديمة.

6. أنشئ المدير الأول. كلمة المرور 14 حرفًا على الأقل، و`Bootstrap__TotpSecret` بصيغة base32، وتضيفه نفسه إلى تطبيق المصادقة:

       docker compose -f compose.production.yaml run --rm \
         -e Bootstrap__Email -e Bootstrap__Password -e Bootstrap__TotpSecret \
         api --bootstrap-admin

   المدير الأول هو المالك: يصل إلى كل المدن، ويُنشأ من الخادم فقط. بعد أي تحديث للنظام أعد الأمر نفسه بالبريد نفسه ليحصل على الصلاحيات الجديدة، ولن تتغير كلمة مروره.

7. أضف الموظفين من تطبيق التحكم: المزيد ← الموظفون والصلاحيات ← إضافة موظف. لكل موظف دور ومدينة واحدة، ولا يصل إلا إلى كباتن مدينته ورحلاتها وتسوياتها.
   - يظهر رمز تفعيل مرة واحدة. سلّمه إلى الموظف مباشرة.
   - يكتب الموظف بريده والرمز في شاشة الدخول، ثم يختار كلمة مروره ويربط تطبيق المصادقة.
   - مراجعة الكباتن غير مفعّلة لأي دور سوى المالك. فعّل «إدارة المستخدمين» للدور الذي تختاره.

8. ابنِ كل تطبيق بملفه:

       flutter build appbundle --dart-define-from-file=/private/rider.json

   `NUQLA_API_URL` هو `https://` متبوعًا بنطاقك. ومعرّفات الفئات في ملفات التطبيقات مطابقة لملف `catalog.json`، فلا تغيّرها.

## إذا تسرّب مفتاح

ألغِه من لوحة الخدمة وأنشئ بديلًا، ثم حدّث `.env` وأعد تشغيل الخادم. تغيير `CashCycle__StartCodeSecret` يبطل رموز بدء الرحلات الجارية، فغيّره في وقت بلا رحلات.
