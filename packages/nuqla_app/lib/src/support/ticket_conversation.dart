import 'dart:async';
import 'package:flutter/material.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'support_desk.dart';
import '../shared/yemen_time.dart';

/// Every message of the open ticket. Riders also answer from here, because the
/// original rider design has a ticket list but no detail screen.
class TicketConversation extends StatefulWidget {
  const TicketConversation(this.desk,{super.key,this.canReply=false,this.refresh});
  /// How often an answer of the other side is looked for while this is open; null never.
  final Duration? refresh;
  final SupportDesk desk;
  final bool canReply;
  @override
  State<TicketConversation> createState()=>_TicketConversationState();
}
class _TicketConversationState extends State<TicketConversation> {
  final _reply=TextEditingController();
  bool _missing=false;
  Timer? _timer;
  @override
  void initState(){
    super.initState();
    if(widget.refresh case final every?)_timer=Timer.periodic(every,(_)=>unawaited(widget.desk.again()));
  }
  @override
  void dispose(){_timer?.cancel();_reply.dispose();super.dispose();}
  Future<void> _send(Ticket t)async{
    final body=_reply.text.trim();
    if(body.isEmpty){setState(()=>_missing=true);return;}
    if(await widget.desk.reply(t.id,body)&&mounted)_reply.clear();
  }
  Future<void> _open(Attachment a)async{
    final bytes=await widget.desk.file(a.id);
    if(bytes==null||!mounted)return;
    await showDialog<void>(context:context,builder:(_)=>Dialog(child:InteractiveViewer(maxScale:6,child:Image.memory(bytes,
      errorBuilder:(_,_,_)=>const Padding(padding:EdgeInsets.all(24),child:Text('تعذر عرض الصورة'))))));
  }
  @override
  Widget build(BuildContext context)=>ListenableBuilder(listenable:widget.desk,builder:(context,_){
    final desk=widget.desk,t=desk.ticket,colors=Theme.of(context).colorScheme;
    return Directionality(textDirection:TextDirection.rtl,child:SafeArea(child:Padding(
      padding:EdgeInsets.fromLTRB(16,16,16,16+MediaQuery.viewInsetsOf(context).bottom),
      child:ConstrainedBox(constraints:BoxConstraints(maxHeight:MediaQuery.sizeOf(context).height*.75),
        child:Column(mainAxisSize:MainAxisSize.min,crossAxisAlignment:CrossAxisAlignment.stretch,children:[
          if(t!=null)Text('${t.referenceNumber} • ${supportStatus(t)}',style:const TextStyle(fontWeight:FontWeight.bold)),
          if(t!=null)Text(t.subject),
          if(desk.busy)const LinearProgressIndicator(),
          const SizedBox(height:8),
          Flexible(child:ListView(shrinkWrap:true,children:[
            for(final m in t?.messages??const <TicketMessage>[])Card(
              color:m.senderId==desk.actorId?colors.primaryContainer:colors.surfaceContainerHighest,
              child:Padding(padding:const EdgeInsets.all(12),child:Column(crossAxisAlignment:CrossAxisAlignment.start,children:[
                SelectableText(m.body),
                for(final a in m.attachments??const <Attachment>[])TextButton.icon(key:ValueKey('ticket-file-${a.id}'),
                  onPressed:desk.busy?null:()=>_open(a),icon:const Icon(Icons.image_outlined),label:const Text('عرض الصورة')),
                Text('${m.senderId==desk.actorId?'أنت':desk.isControl?t!.requesterDisplayName??'العميل':'الدعم'} • ${auditTime(m.createdAt)}',
                  style:Theme.of(context).textTheme.bodySmall),
              ]))),
          ])),
          if(desk.error!=null)Text(desk.error!,style:TextStyle(color:colors.error)),
          if(widget.canReply&&t!=null)t.status=='closed'?const Text('التذكرة مغلقة. افتح طلبًا جديدًا إذا احتجت المساعدة.'):
            Row(children:[
              Expanded(child:TextField(key:const ValueKey('ticket-reply'),controller:_reply,minLines:1,maxLines:4,maxLength:2000,
                onChanged:(_){if(_missing)setState(()=>_missing=false);},
                decoration:InputDecoration(hintText:'اكتب ردك',counterText:'',errorText:_missing?'اكتب ردك أولًا':null))),
              IconButton(key:const ValueKey('ticket-send'),onPressed:desk.busy?null:()=>_send(t),tooltip:'إرسال',icon:const Icon(Icons.send)),
            ]),
        ])))));
  });
}
