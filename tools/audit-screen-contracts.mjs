import {values,localScreenNotes} from './review-screen-values.mjs';
import fs from 'node:fs';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
const spec=JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json'));
const trace=JSON.parse(fs.readFileSync('docs/contracts/screen-traceability.json'));
const source=JSON.parse(fs.readFileSync(process.argv[2]||'/root/nuqla/qualification/after-fix/source-text.json'));
const ops=new Map(Object.entries(spec.paths).flatMap(([path,methods])=>Object.entries(methods).map(([method,o])=>[o.operationId,{...o,method,path}])));
const screens=new Map(trace.map(r=>[r.app.toLowerCase()+'-'+r.number,r]));
// Explicit command intent reviewed against the actual screen number and registry action label.
const actions={
'rider-04':{'تأكيد الحجز':'bookTrip'},'rider-05':{'تأكيد الحجز':'bookTrip'},'rider-06':{'تأكيد الحجز':'bookTrip'},
'rider-11':{'إرسال رمز التحقق':'requestOtp'},'rider-12':{'تأكيد':'verifyOtp'},
'rider-13':{'حفظ':'updateProfile,requestPhoneChange,confirmPhoneChange'},
'rider-14':{'حفظ العنوان':'savePlace'},'rider-15':{'حفظ العنوان':'savePlace'},'rider-16':{'حفظ':'savePlace'},
'rider-17':{'متابعة':'quoteTopUp'},'rider-18':{'تأكيد الدفع':'createTopUp'},
'rider-19':{'تطبيق الرمز':'checkCoupon'},'rider-20':{'متابعة':'reverseGeocode,savePlace'},
'rider-23':{'متابعة':'createPayment,createTopUp,getPayment'},
'rider-25':{'حفظ':'updatePreferences'},'rider-28':{'مشاركة الرابط':'getReferral'},
'rider-37':{'إرسال التقييم':'rateTrip'},'rider-38':{'تأكيد الإلغاء':'quoteCancellation,transitionTrip'},
'rider-42':{'إعادة البحث':'quoteFareOptions'},'rider-43':{'إعادة المحاولة':'getPayment'},
'rider-45':{'عرض حالة العملية':'getPayment'},'rider-46':{'إعادة الاتصال':'getTrip,getTripLocation'},
'rider-49':{'إجراء بديل':'requestOtp'},
'rider-52':{'طلب حذف الحساب (معاينة)':'requestDeletionChallenge,requestDeletion'},
'rider-53':{'مراجعة التحويل':'quoteTransfer'},'rider-54':{'إرسال الطلب':'createAttachmentUpload,completeAttachmentUpload,getAttachmentUploadState,createTicket'},
'rider-55':{'تأكيد التحويل':'transferFunds'},'rider-56':{'مشاركة الفاتورة':'getReceipt'},
'rider-57':{'مشاركة الرابط':'shareTrip'},
'captain-01':{'إيقاف العمل':'setAvailability'},
'captain-02':{'قبول الرحلة':'acceptOffer'},'captain-03':{'متابعة':'transitionTrip'},
'captain-05':{'بدء الرحلة':'transitionTrip'},'captain-06':{'متابعة':'transitionTrip'},
'captain-07':{'تأكيد استلام الأجرة':'confirmCashReceipt'},
'captain-21':{'بدء العمل':'setAvailability'},'captain-23':{'متابعة':'requestOtp,verifyOtp,registerCaptain'},
'captain-24':{'إرسال للمراجعة':'createDocumentUpload,completeDocumentUpload,getDocumentUploadState,submitCaptainIdentity'},
'captain-25':{'حفظ':'updateVehicle'},'captain-26':{'إرسال طلب السحب':'createPayoutMethod,requestWithdrawal'},
'captain-27':{'إرسال البلاغ':'createAttachmentUpload,completeAttachmentUpload,getAttachmentUploadState,createIncident'},'captain-28':{'إرسال التقييم':'rateTrip'},
'captain-29':{'تفعيل وضع العودة':'setHomewardMode'},'captain-31':{'تأكيد الإلغاء':'quoteCancellation,transitionTrip'},
'captain-33':{'حفظ المصروف':'addExpense'},'captain-34':{'إرسال للمراجعة':'createDocumentUpload,completeDocumentUpload,getDocumentUploadState,submitDocument'},
'captain-43':{'استئناف العمل':'setAvailability'},'captain-44':{'دخول':'requestOtp,verifyOtp'},
'captain-45':{'حفظ':'updateProfile,requestPhoneChange,confirmPhoneChange'},'captain-46':{'إرسال':'createAttachmentUpload,completeAttachmentUpload,getAttachmentUploadState,addTicketMessage'},
'captain-47':{'بدء الاستراحة':'setAvailability'},'captain-52':{'تأكيد الرفض':'rejectOffer'},
'control-05':{'تأكيد إعادة التعيين':'reassignTrip'},'control-08':{'اعتماد المستندات':'reviewDocument,reviewCaptain'},
'control-30':{'حفظ قواعد التسعير':'updatePricing'},'control-31':{'حفظ القواعد':'updateDispatch'},
'control-32':{'نشر العرض':'createPromotion,updatePromotion'},'control-33':{'اعتماد التسوية':'requestSettlementApproval'},
'control-34':{'مراجعة الاسترداد':'requestRefundApproval'},'control-35':{'إنشاء الحساب':'createStaff'},
'control-36':{'تصدير التقرير':'createExport'},'control-37':{'حفظ المنطقة':'createZone,updateZone'},
'control-38':{'دخول آمن':'adminLogin'},'control-39':{'مراجعة الإجراء':'requestCaptainAccountApproval,requestRiderAccountApproval'},
'control-40':{'الاتصال بالطرفين':'createTripContact','إلغاء الرحلة — مراجعة الأحداث':'quoteCancellation,transitionTrip'},
'control-42':{'تسجيل قرار المراجعة':'decideFraudReview'},'control-43':{'اعتماد المطابقة':'requestReconciliationApproval'},
'control-44':{'حفظ الصلاحيات':'updateStaffRole,updateStaff'},'control-48':{'تأكيد الاعتماد':'decideApproval'},
'control-52':{'إعادة المحاولة':'createExport'},'control-57':{'تأكيد الرفض':'reviewDocument'},
'control-58':{'مراجعة التعديل':'updatePricing'},'control-59':{'حفظ الفئة':'updateCategory'},
'control-60':{'مراجعة الإرسال':'previewNotification'},'control-61':{'تأكيد الإرسال':'sendNotification'},
'control-62':{'عرض النتائج':'listTrips'},'control-63':{'مراجعة القرار':'resolveIncident,assignIncident'},
'control-64':{'حفظ وإرسال':'updateTicket'},'control-65':{'عرض النتائج':'listCaptains'},
'control-66':{'حفظ السياسة':'updateSecurityPolicy'}
};
// Exact visible labels for business-critical inputs and outputs; other source nodes remain explicitly unclassified.
const fields={
'rider-07':'رصيد المحفظة=Wallet.available;الإكرامية التلقائية=Preferences.autoTipBasisPoints',
'rider-09':'نقطة الانطلاق=Trip.pickup;عنوان النزول=Trip.destination;إجمالي التكلفة=Trip.finalFare',
'rider-10':'اللغة=Preferences.language;إشعارات الرحلات=Preferences.pushEnabled',
'rider-11':'رقم الهاتف=OtpRequest.phone',
'rider-12':'رمز التحقق=OtpVerify.code',
'rider-13':'الاسم=UpdateProfile.fullName;الهاتف=PhoneChangeRequest.newPhone;البريد الإلكتروني=UpdateProfile.email;رقم الطوارئ=UpdateProfile.emergencyPhone',
'rider-14':'اسم المكان=SavePlace.label;العنوان=SavePlace.address',
'rider-15':'اسم المكان=SavePlace.label;العنوان=SavePlace.address',
'rider-16':'اسم المكان=SavePlace.label;العنوان=SavePlace.address',
'rider-17':'المبلغ=TopUpQuoteRequest.amount;طريقة الدفع=TopUpQuoteRequest.paymentMethodId',
'rider-18':'المبلغ=TopUpQuote.amount;رسوم العملية=TopUpQuote.fee;الإجمالي=TopUpQuote.total',
'rider-19':'رمز الخصم=CouponCheck.code',
'rider-22':'المحفظة=Wallet.available;محفظة إلكترونية=PaymentMethod.providerId',
'rider-25':'بدون إكرامية=Preferences.autoTipBasisPoints;5%=Preferences.autoTipBasisPoints;10%=Preferences.autoTipBasisPoints;20%=Preferences.autoTipBasisPoints;30%=Preferences.autoTipBasisPoints',
'rider-28':'رابط الدعوة=Referral.shareUrl',
'rider-35':'رمز التحقق=TripStartCode.code',
'rider-37':'التقييم=TripRating.score;الإكرامية=TripRating.tipBasisPoints;ملاحظات=TripRating.comment',
'rider-38':'سبب الإلغاء=CancellationRequest.reasonCode;رسوم الإلغاء=CancellationQuote.fee',
'rider-52':'سبب الحذف=AccountDeletionRequest.reasonCode;رصيد المحفظة=Wallet.available;رمز التحقق=AccountDeletionRequest.code',
'rider-53':'رقم المستفيد=TransferQuoteRequest.recipientPhone;المبلغ=TransferQuoteRequest.amount;ملاحظات=TransferQuoteRequest.notes',
'rider-54':'الموضوع=TicketInput.subject;رقم الرحلة=TicketInput.tripId;الوصف=TicketInput.message;مرفقات=TicketInput.attachmentIds',
'rider-55':'المستفيد=TransferQuote.maskedRecipient;المبلغ=TransferQuote.amount;الرسوم=TransferQuote.fee',
'rider-56':'أجرة الرحلة=TripReceipt.fare;الانتظار=TripReceipt.waitingFee;الإكرامية=TripReceipt.tip;الخصم=TripReceipt.discount;الإجمالي المدفوع=TripReceipt.paid',
'rider-57':'حالة الرحلة=Trip.status;رابط المشاركة=ShareLink.url',
'rider-60':'رقم العملية=PaymentReceipt.reference;المبلغ=PaymentReceipt.amount;الحالة=PaymentReceipt.status;المزود=PaymentReceipt.providerName;التاريخ=PaymentReceipt.occurredAt',
'captain-02':'نقطة الالتقاء=TripOffer.pickup;الوجهة=TripOffer.destination',
'captain-05':'رمز الرحلة=TripAction.startCode',
'captain-07':'إجمالي الأجرة=TripFinancialSummary.fare;العمولة=TripFinancialSummary.commission;صافي أرباحك=TripFinancialSummary.netEarnings;المسافة والمدة=TripFinancialSummary.distanceMeters,TripFinancialSummary.durationSeconds',
'captain-08':'صافي الأرباح=Earnings.net;الرحلات=Earnings.trips;ساعات الاتصال=Earnings.onlineMinutes;الأداء خلال الأسبوع=Earnings.daily',
'captain-09':'الرصيد المتاح=Wallet.available',
'captain-11':'تقييم العملاء=CaptainPerformance.rating;نسبة القبول=CaptainPerformance.acceptanceBasisPoints;نسبة الإلغاء=CaptainPerformance.cancellationBasisPoints;إتمام الرحلات=CaptainPerformance.completionBasisPoints;الأداء خلال الأسبوع=CaptainPerformance.daily',
'captain-20':'اللغة=Preferences.language;الإشعارات=Preferences.pushEnabled',
'captain-23':'الاسم الكامل=CaptainRegistration.fullName;الهاتف=OtpRequest.phone;المدينة=CaptainRegistration.cityId',
'captain-24':'الرقم الوطني=CaptainIdentitySubmission.nationalNumber;صورة الهوية=CaptainIdentitySubmission.identityUploadId;رخصة القيادة=CaptainIdentitySubmission.drivingLicenseUploadId',
'captain-25':'الماركة=VehicleInput.make;الموديل=VehicleInput.model;رقم اللوحة=VehicleInput.plate;سنة الصنع=VehicleInput.manufactureYear',
'captain-26':'المبلغ=WithdrawalRequest.amount;المحفظة=PayoutMethodInput.providerId;رقم الحساب=PayoutMethodInput.accountPhone',
'captain-27':'نوع المشكلة=IncidentInput.category;الوصف=IncidentInput.description;مرفقات=IncidentInput.attachmentIds',
'captain-28':'التقييم=TripRating.score;ملاحظات=TripRating.comment',
'captain-29':'الوجهة=HomewardMode.destination;الوقت=HomewardMode.until',
'captain-30':'نقطة الالتقاء=Trip.pickup;الوجهة=Trip.destination;المسافة والمدة=TripFinancialSummary.distanceMeters,TripFinancialSummary.durationSeconds;الأجرة=TripFinancialSummary.fare;العمولة=TripFinancialSummary.commission;صافي الأرباح=TripFinancialSummary.netEarnings',
'captain-31':'وقت الانتظار=Trip.waitStartedAt;سبب الإلغاء=CancellationRequest.reasonCode;رسوم الانتظار=CancellationQuote.fee',
'captain-32':'الفترة=Settlement.periodFrom,Settlement.periodTo;إجمالي الأجرة=Settlement.gross;العمولة=Settlement.commission;المبالغ المدفوعة نقداً=Settlement.cashCollected;صافي التسوية=Settlement.net;الحالة=Settlement.status',
'captain-33':'الفئة=ExpenseInput.category;المبلغ=ExpenseInput.amount;التاريخ=ExpenseInput.incurredAt;ملاحظات=ExpenseInput.notes',
'captain-34':'نوع المستند=DocumentInput.kind;تاريخ الانتهاء=DocumentInput.expiresAt;الصورة=DocumentInput.uploadId',
'captain-35':'الحالة=Ticket.status;الموضوع=Ticket.subject;رد الدعم=Ticket.messages;المرفقات=TicketMessage.attachments',
'captain-44':'رقم الهاتف=OtpRequest.phone;رمز التحقق=OtpVerify.code',
'captain-45':'الاسم=UpdateProfile.fullName;الهاتف=PhoneChangeRequest.newPhone;البريد=UpdateProfile.email;جهة الطوارئ=UpdateProfile.emergencyPhone',
'captain-46':'رقم التذكرة=Ticket.referenceNumber;الرسالة=MessageInput.body;المرفق=MessageInput.attachmentIds',
'captain-47':'المدة=Availability.breakUntil',
'captain-49':'إجمالي المصروفات=ExpenseSummary.totalExpenses;صافي الأرباح=ExpenseSummary.netAfterExpenses',
'control-04':'الراكب=Trip.rider;الكابتن=Trip.captain;التكلفة=Trip.finalFare;سجل الحالة=Trip.timeline',
'control-05':'سبب التدخل=TripReassignment.reasonCode',
'control-10':'المحفظة=RiderAdminSummary.wallet;الرحلات=RiderAdminSummary.tripCount;الشكاوى=RiderAdminSummary.openTicketCount',
'control-13':'سعر الانتظار=PricingRule.waitingPerMinute;التسعير الديناميكي=PricingRule.peakMultiplierBasisPoints;العمولة=PricingRule.commissionBasisPoints',
'control-14':'وقت الوصول=DispatchRule.etaWeightBasisPoints;المسافة الفعلية=DispatchRule.distanceWeightBasisPoints;التقييم=DispatchRule.ratingWeightBasisPoints;عدالة التوزيع=DispatchRule.fairnessWeightBasisPoints;حد البحث=DispatchRule.radiusMeters,DispatchRule.offerTimeoutSeconds',
'control-21':'الرحلة=Incident.tripId;آخر تحديث=Incident.updatedAt;تعيين مسؤول=IncidentAssignment.staffId',
'control-39':'الكابتن=Captain.referenceNumber;السبب=AccountAction.reasonCode;المدة=AccountAction.until;ملاحظات التدقيق=AccountAction.notes',
'control-41':'الحالة=Ticket.status;الرحلة=Ticket.tripId;الموضوع=Ticket.subject;المسؤول=Ticket.assignedStaffId;الملاحظات=Ticket.messages',
'control-42':'نوع التنبيه=FraudReview.alertType;المبلغ=FraudReview.amount;الحساب=FraudReview.accountReference;الدليل=FraudReview.evidenceSummary;الحالة=FraudReview.status',
'control-43':'مزود الدفع=Reconciliation.providerName;مرجع داخلي=Reconciliation.internalReference;مرجع المزود=Reconciliation.providerReference;المبلغ الداخلي=Reconciliation.internalAmount;المبلغ لدى المزود=Reconciliation.providerAmount;الحالة=Reconciliation.status',
'control-47':'طابور العمليات=SystemStatus.pendingJobs;آخر حادث=SystemStatus.lastIncidentSummary',
'control-48':'العملية=Approval.actionType;المرجع=Approval.referenceNumber;المبلغ=Approval.amount;سبب الاعتماد=ApprovalConfirmation.notes',
'control-57':'سبب الرفض=DocumentDecision.reasonCode;تعليمات إعادة الرفع=DocumentDecision.reuploadInstructions',
'control-58':'نسبة العمولة=PricingRule.commissionBasisPoints;تاريخ التفعيل=PricingRule.effectiveFrom',
'control-59':'اسم الفئة=VehicleCategoryInput.name;عدد الركاب=VehicleCategoryInput.seats;حالة الخدمة=VehicleCategoryInput.enabled;متطلبات المركبة=VehicleCategoryInput.vehicleRequirements',
'control-60':'الجمهور=NoticeInput.audience;المدينة=NoticeInput.cityId;العنوان=NoticeInput.title;النص=NoticeInput.body',
'control-61':'الجمهور المستهدف=NoticePreview.recipientCount;المدينة=NoticePreview.cityId;وقت الإرسال=NoticeInput.scheduledAt;النص=NoticeInput.body',
'control-62':'المدينة=@listTrips.cityId;الحالة=@listTrips.status;الفترة=@listTrips.from,@listTrips.to;طريقة الدفع=@listTrips.paymentMethodId;الفئة=@listTrips.categoryId',
'control-63':'القرار=IncidentDecision.decision;المسؤول=IncidentDecision.assignedStaffId;سبب القرار=IncidentDecision.reasonCode',
'control-64':'الحالة=TicketUpdate.status;المسؤول=TicketUpdate.assignedStaffId;الرد=TicketUpdate.message',
'control-65':'المدينة=@listCaptains.cityId;الحالة=@listCaptains.availability;الفئة=@listCaptains.categoryId;التوثيق=@listCaptains.documentStatus',
'control-66':'المصادقة الثنائية=SecurityPolicyInput.staffMfaRequired;انتهاء الجلسة=SecurityPolicyInput.sessionMinutes;حد محاولات الدخول=SecurityPolicyInput.maxLoginAttempts;اعتماد العمليات المالية=SecurityPolicyInput.financialApprovalRequired',
'control-70':'إجمالي الأجرة=Settlement.gross;عمولة المنصة=Settlement.commission;مدفوعات نقدية=Settlement.cashCollected;التسوية المطلوبة=Settlement.net',
'control-74':'المزود=PaymentProviderStatus.name;حالة الخدمة=PaymentProviderStatus.status;وضع التشغيل=PaymentProviderStatus.mode;آخر مطابقة=PaymentProviderStatus.lastReconciledAt;معدل النجاح=PaymentProviderStatus.successBasisPoints',
'control-75':'الإجراء=AuditEvent.action;المستخدم=AuditDetail.actorDisplayName;القيمة السابقة=AuditDetail.previousValue;القيمة الجديدة=AuditDetail.newValue;الوقت=AuditEvent.occurredAt'
};
const checks=[];
function fieldExists(f){const [root,...rest]=f.split('.');if(root.startsWith('@'))return ops.get(root.slice(1))?.parameters.some(p=>p.name===rest[0]);return !!spec.components.schemas[root]?.properties[rest[0]];}
const rows=[];let textCount=0, actionCount=0, mappedFields=0, unmatchedLabels=0, commandCount=0, navCount=0, localCount=0, previewCount=0, unresolvedActions=0;
for(const role of ['rider','captain','control']){
 const content=fs.readFileSync('apps/'+role+'/lib/navigation_registry.dart','utf8');
 const registry=[...content.matchAll(/ScreenAction\(\s*"([^"]+)",\s*"([^"]+)",\s*Rect\.fromLTWH\([^)]*\),\s*(\d+|null)/g)];
 for(const [key,r] of screens.entries()){
 if(!key.startsWith(role+'-'))continue;
 assert(source[key],key);
 const textMap=new Map((fields[key]||'').split(';').filter(Boolean).map(x=>{const j=x.indexOf('=');return[x.slice(0,j),x.slice(j+1).split(',')];}));
 for(const [label,refs] of textMap){for(const ref of refs)assert(fieldExists(ref),key+' '+ref);const matches=source[key].filter(t=>t.text===label);if(!matches.length){unmatchedLabels++;checks.push({screen:key,label,refs,status:'label-not-found'});}else{mappedFields++;checks.push({screen:key,label,nodeIds:matches.map(t=>t.id),refs,status:'schema-field-exists; UI binding unimplemented'});}}
 const indexed=new Map();
 for(const entry of (values[key]||'').split(';').filter(Boolean)){
   const [indexes,refs]=entry.split('=');
   for(const index of indexes.split(',').map(Number)){
     assert(source[key][index],key+' invalid index '+index);assert(!indexed.has(index),key+' duplicate index '+index);
     for(const ref of refs.split(','))assert(ref.startsWith('L:')||ref.startsWith('G:')||fieldExists(ref),key+' invalid reference '+ref);
     indexed.set(index,refs.split(','));
   }
 }
 assert(values[key]||localScreenNotes[key],key+' missing semantic review');
 const textNodes=source[key].map((t,i)=>{
   textCount++;
   const refs=indexed.get(i)||textMap.get(t.text);
   const base={nodeId:t.id,textHash:crypto.createHash('sha256').update(t.text).digest('hex')};
   if(refs?.[0]?.startsWith('G:'))return {...base,status:'known-contract-gap',reason:refs[0].slice(2)};
   if(refs?.[0]?.startsWith('L:'))return {...base,status:'local-state-reviewed',reason:refs[0].slice(2)};
   if(refs)return {...base,fields:refs,status:'contract-field-mapped',binding:'proposed-not-runtime-verified'};
   if(/^(10:27|▮▮  ◉  85%|[‹›×•…✓!]|\s*)$/.test(t.text))return {...base,status:'system-or-decorative'};
   return {...base,status:'static-copy-reviewed',binding:'static text; confirm state guard during functional acceptance'};
 });
 const a=registry.filter(m=>m[1].startsWith(key+'-')).map(m=>{
 actionCount++;const label=m[2],target=m[3]==='null'?null:role+'-'+m[3].padStart(2,'0'),commands=(actions[key]?.[label]||'').split(',').filter(Boolean);
 for(const c of commands){assert(ops.has(c),key+' '+c);assert(ops.get(c)['x-roles'].includes(role)||ops.get(c)['x-roles'].includes('anonymous'),key+' unauthorized '+c);}
 if(target)assert(screens.has(target),target);
 let status;if(/محاكاة|معاينة/.test(label)){status='preview-only';previewCount++;}
 else if(commands.length){status='command-contract-mapped';commandCount++;}
 else if(target){status='navigation-only-implemented';navCount++;}
 else if(label==='رجوع'||/^(نقداً|المحفظة|محفظة إلكترونية|جوالي|جيب|كاش|بيس|ون كاش|سبأكاش|فلوسك|بدون إكرامية|[0-9]+%|تأكيد طريقة الدفع|المسافة بعيدة|غير متاح حالياً|سبب آخر)$/.test(label)){status='local-choice-or-back';localCount++;}
 else {status='semantic-review-required';unresolvedActions++;}
 return {id:m[1],label,target,operations:commands,status,backendIntegration:'not-verified'};
 });
 rows.push({screen:key,figmaId:r.figmaId,title:r.title,screenOperationIds:r.screenOperationIds,reviewNote:localScreenNotes[key]||'Semantic text and sample-value review; actual field binding and state transitions pending.',actions:a,textNodes});
 }
}
assert.equal(rows.length,188);assert.equal(actionCount,592);assert.equal(textCount,2420);
const summary={screens:rows.length,sourceTextNodes:textCount,actions:actionCount,mappedFieldLabels:mappedFields,unmatchedFieldLabels:unmatchedLabels,commandActions:commandCount,navigationActions:navCount,localActions:localCount,previewActions:previewCount,unresolvedActions,fieldReviewRemaining:rows.flatMap(r=>r.textNodes).filter(t=>t.status==='semantic-review-required').length,knownContractGaps:rows.flatMap(r=>r.textNodes).filter(t=>t.status==='known-contract-gap').length,semanticTextCounts:Object.fromEntries([...new Set(rows.flatMap(r=>r.textNodes).map(n=>n.status))].map(k=>[k,rows.flatMap(r=>r.textNodes).filter(n=>n.status===k).length])),implementedBusinessOperations:0,implementedHealthOperations:1,operationCount:ops.size,uniquePaths:Object.keys(spec.paths).length};
fs.writeFileSync('docs/contracts/screen-field-action-audit.json',JSON.stringify({summary,fieldChecks:checks,screens:rows},null,2)+'\n');
console.log(JSON.stringify(summary,null,2));console.log('Missing exact labels',checks.filter(c=>c.status==='label-not-found'));
