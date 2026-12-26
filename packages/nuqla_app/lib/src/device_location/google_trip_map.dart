import 'package:nuqla_app/src/shared/app_clock.dart';
import 'dart:async';
import 'package:flutter/foundation.dart';
import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:nuqla_api_client/nuqla_api_client.dart';
import 'package:nuqla_core/nuqla_core.dart';

/// Only the already-authorized map presentation crosses the native bridge.
/// The actual route geometry is not inferred from two endpoints.
final class TripMapFrame {
  TripMapFrame({required this.tripId,required this.version,required List<GeoPoint> points,
    required this.captain,required this.target,required this.expiresAt,
    required this.top,required this.bottom,this.toPickup=false}):points=List.unmodifiable(points) {
    if(version<1||this.points.length<2||this.points.length>10000||
        [...this.points,captain,target].any((p)=>!validPoint(p))||
        this.points.every((p)=>p.latitude==this.points.first.latitude&&p.longitude==this.points.first.longitude)||
        top<0||top>200||bottom<0||bottom>200)throw const FormatException('Invalid map frame');
  }
  final String tripId;
  final int version,top,bottom;
  final List<GeoPoint> points;
  final GeoPoint captain,target;
  final DateTime expiresAt;
  /// The captain is still on the way to the rider.
  final bool toPickup;
  static bool validPoint(GeoPoint p)=>p.latitude.isFinite&&p.longitude.isFinite&&
      p.latitude.abs()<=90&&p.longitude.abs()<=180;
  bool get fresh {
    final remaining=expiresAt.difference(appClock.now().toUtc());
    return remaining>Duration.zero&&remaining<=const Duration(seconds:30);
  }
  static List<double> _pair(GeoPoint p)=>[p.latitude,p.longitude];
  Map<String,dynamic> toNative()=>{
    'points':points.map(_pair).toList(growable:false),'captain':_pair(captain),
    'target':_pair(target),'top':top,'bottom':bottom,'expiresAt':expiresAt.millisecondsSinceEpoch,
  };
}

Widget unavailableTripMap(String message)=>Builder(builder:(context){
  final glass=Glass.of(context);
  return ColoredBox(color:glass.map.land,child:Center(child:Text(message,
    textDirection:TextDirection.rtl,style:glass.words(14.5,color:glass.quiet))));
});

/// Reuse the platform view while the same current trip's route updates.
/// Native independently expires every frame, including when Dart stalls.
final class GoogleTripMap extends StatefulWidget {
  const GoogleTripMap({super.key,required this.frame});
  final TripMapFrame frame;
  @override
  State<GoogleTripMap> createState()=>_GoogleTripMapState();
}
final class _GoogleTripMapState extends State<GoogleTripMap> {
  MethodChannel? _channel;
  bool _failed=false;
  int _revision=0;
  @override
  void didUpdateWidget(covariant GoogleTripMap oldWidget){
    super.didUpdateWidget(oldWidget);
    if(!identical(oldWidget.frame,widget.frame))unawaited(_send());
  }
  Future<void> _send()async{
    final channel=_channel;
    if(channel==null)return;
    final generation=++_revision;
    final frame=widget.frame;
    try{
      if(!frame.fresh){
        await channel.invokeMethod<void>('clear');
        return;
      }
      final ok=await channel.invokeMethod<bool>('update',frame.toNative());
      if(mounted&&generation==_revision&&ok!=true)setState(()=>_failed=true);
    }catch(_){
      if(mounted&&generation==_revision)setState(()=>_failed=true);
    }
  }
  @override
  Widget build(BuildContext context){
    if(!widget.frame.fresh||_failed||kIsWeb||defaultTargetPlatform!=TargetPlatform.android)
      return unavailableTripMap('الموقع أو المسار غير متاح');
    return AndroidView(viewType:'nuqla/trip-map',
      key:ValueKey(widget.frame.tripId),
      creationParams:widget.frame.toNative(),creationParamsCodec:const StandardMessageCodec(),
      gestureRecognizers:{Factory<OneSequenceGestureRecognizer>(()=>EagerGestureRecognizer())},
      onPlatformViewCreated:(id){
        if(!mounted)return;
        _channel=MethodChannel('nuqla/trip-map/$id');
        unawaited(_send());
      });
  }
  @override
  void dispose(){
    ++_revision;
    final channel=_channel;_channel=null;
    if(channel!=null)unawaited(channel.invokeMethod<void>('clear').catchError((Object _){}));
    super.dispose();
  }
}

typedef TripMapBuilder=Widget Function(TripMapFrame frame);
typedef PickupMapBuilder=Widget Function(GeoPoint anchor,GeoPoint? candidate,
    VoidCallback moving,ValueChanged<GeoPoint> selected);

/// Only a real native user gesture can request a new geocode; moving
/// immediately revokes the old confirmed address before idle resolution.
final class GooglePickupMap extends StatefulWidget {
  const GooglePickupMap({super.key,required this.anchor,required this.candidate,
    required this.moving,required this.selected});
  final GeoPoint anchor;
  final GeoPoint? candidate;
  final VoidCallback moving;
  final ValueChanged<GeoPoint> selected;
  @override
  State<GooglePickupMap> createState()=>_GooglePickupMapState();
}
final class _GooglePickupMapState extends State<GooglePickupMap>{
  MethodChannel? _channel;
  bool _failed=false;
  static List<double> _pair(GeoPoint p)=>[p.latitude,p.longitude];
  Future<void> _candidate()async{
    final channel=_channel;
    if(channel==null)return;
    try{
      final point=widget.candidate;
      await channel.invokeMethod<bool>('candidate',point==null?null:_pair(point));
    }catch(_){if(mounted)setState(()=>_failed=true);}
  }
  @override
  void didUpdateWidget(covariant GooglePickupMap oldWidget){
    super.didUpdateWidget(oldWidget);
    if(!identical(oldWidget.candidate,widget.candidate))unawaited(_candidate());
  }
  @override
  Widget build(BuildContext context){
    if(_failed||kIsWeb||defaultTargetPlatform!=TargetPlatform.android||
        !TripMapFrame.validPoint(widget.anchor))
      return unavailableTripMap('خريطة Google غير متاحة');
    return AndroidView(viewType:'nuqla/pickup-map',creationParamsCodec:const StandardMessageCodec(),
      creationParams:{'anchor':_pair(widget.anchor),
        'candidate':widget.candidate==null?null:_pair(widget.candidate!)},
      gestureRecognizers:{Factory<OneSequenceGestureRecognizer>(()=>EagerGestureRecognizer())},
      onPlatformViewCreated:(id){
        if(!mounted)return;
        final channel=MethodChannel('nuqla/pickup-map/$id');
        _channel=channel;
        channel.setMethodCallHandler((call)async{
          if(!mounted||!identical(_channel,channel))return null;
          if(call.method=='moving'){widget.moving();return null;}
          if(call.method=='selected'){
            final pair=call.arguments;
            if(pair is List&&pair.length==2&&pair[0] is num&&pair[1] is num){
              final point=GeoPoint(latitude:(pair[0] as num).toDouble(),longitude:(pair[1] as num).toDouble());
              if(TripMapFrame.validPoint(point))widget.selected(point);
            }
          }
          return null;
        });
        unawaited(_candidate());
      });
  }
  @override
  void dispose(){_channel?.setMethodCallHandler(null);_channel=null;super.dispose();}
}
