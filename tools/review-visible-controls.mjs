import fs from 'node:fs';
import assert from 'node:assert/strict';
import crypto from 'node:crypto';
const spec=JSON.parse(fs.readFileSync('docs/contracts/openapi.v1.json'));
const trace=JSON.parse(fs.readFileSync('docs/contracts/screen-traceability.json'));
const source=JSON.parse(fs.readFileSync(process.argv[2]||'/root/nuqla/qualification/after-fix/source-text.json'));
const operations=new Map(Object.values(spec.paths).flatMap(Object.values).map(o=>[o.operationId,o]));
// Visible design controls with compound, missing or misleading preview registry handlers.
const cases=[
 ['rider-33',7,'اتصال بالكابتن   •   مشاركة الرحلة','createTripContact,shareTrip','Split into two independent actions; contact captain only; sharing opens confirmation.'],
 ['rider-33',9,'تفاصيل الرحلة','getTrip','Read assigned trip; no transition.'],
 ['rider-34',7,'اتصال بالكابتن   •   مشاركة الرحلة','createTripContact,shareTrip','Split call and share.'],
 ['rider-36',7,'اتصال بالكابتن   •   مشاركة الرحلة','createTripContact,shareTrip','Split call and share.'],
 ['rider-41',7,'بلاغ طوارئ','createIncident','SOS category; do not silently treat as ordinary support ticket.'],
 ['rider-41',8,'تواصل مع فريق السلامة','getSupportContact','Safe support contact; no direct phone data disclosure.'],
 ['rider-44',8,'عرض الإيصال','getPaymentReceipt','Use receipt ID from confirmed payment.'],
 ['rider-49',7,'إعادة إرسال الرمز','requestOtp','New challenge; respect resendAfter.'],
 ['rider-52',10,'طلب حذف الحساب','requestDeletionChallenge,requestDeletion','Verify purpose-bound challenge before mutation.'],
 ['rider-57',11,'اختر جهة اتصال','','Device contact picker; no address book upload.'],
 ['captain-03',9,'اتصال بالراكب','createTripContact','Contact assigned rider.'],
 ['captain-04',9,'اتصال بالراكب','createTripContact','Contact assigned rider.'],
 ['captain-06',9,'اتصال بالراكب','createTripContact','Contact assigned rider.'],
 ['captain-17',7,'الاتصال بالدعم','getSupportContact','Return scoped support contact.'],
 ['captain-18',3,'إبلاغ عن حادث','createIncident','Incident input and optional verified attachments.'],
 ['captain-18',5,'مشاركة حالة الرحلة','shareTrip','Share only assigned active trip.'],
 ['captain-18',7,'رقم الطوارئ','getSupportContact','Use configured emergency/support contact, not fabricated number.'],
 ['captain-20',9,'تسجيل الخروج','logout','Revoke session; clear local credentials.'],
 ['captain-22',7,'إعادة المحاولة','getTrip,getTripLocation','Refresh authoritative snapshot; do not replay mutation without same key.'],
 ['captain-24',6,'إرفاق صورة','createDocumentUpload,completeDocumentUpload,getDocumentUploadState','Identity upload; verified before submission.'],
 ['captain-24',8,'إرفاق صورة','createDocumentUpload,completeDocumentUpload,getDocumentUploadState','Driving-license upload; verified before submission.'],
 ['captain-27',8,'إضافة ملف','createAttachmentUpload,completeAttachmentUpload,getAttachmentUploadState','Verified attachment.'],
 ['captain-34',9,'إرفاق ملف واضح','createDocumentUpload,completeDocumentUpload,getDocumentUploadState','Replacement document.'],
 ['control-21',9,'التواصل مع الراكب','createTripContact','Control contact target rider; resource permission.'],
 ['control-40',7,'الاتصال بالطرفين','createTripContact','Two explicit party-specific sessions; not a support-ticket mutation.'],
 ['control-40',10,'إلغاء الرحلة','quoteCancellation,transitionTrip','Quote/reason/confirmation then authorized transition.'],
 ['control-53',8,'عرض التقرير','getExport','Read ready export, authorized short-lived URL.'],
 ['control-74',19,'إدارة الإعدادات','getPaymentProvider,updatePaymentProvider','Read and update enabled/mode; secret handling provider-specific.']
];
const rows=cases.map(([screen,index,label,ids,note])=>{
 const node=source[screen][index];assert.equal(node.text,label,screen+' source text changed');
 const role=screen.split('-')[0];const screenRow=trace.find(x=>x.app.toLowerCase()+'-'+x.number===screen);assert(screenRow);
 const opIds=ids.split(',').filter(Boolean);
 for(const id of opIds){assert(operations.has(id),id);assert(operations.get(id)['x-roles'].includes(role)||operations.get(id)['x-roles'].includes('anonymous'),screen+' '+id);assert(screenRow.screenOperationIds.includes(id),screen+' missing '+id);}
 return {screen,sourceIndex:index,nodeId:node.id,textHash:crypto.createHash('sha256').update(node.text).digest('hex'),label,operationIds:opIds,classification:opIds.length?'contract-mapped':'device-local',note};
});
fs.writeFileSync('docs/contracts/visible-control-review.json',JSON.stringify(rows,null,2)+'\n');
console.log('Supplemental visible controls reviewed:',rows.length);
