package com.nuqla.maps

import android.content.Context
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import android.view.Gravity
import android.view.View
import android.widget.FrameLayout
import android.widget.TextView
import androidx.lifecycle.DefaultLifecycleObserver
import androidx.lifecycle.LifecycleOwner
import androidx.lifecycle.Lifecycle
import com.google.android.gms.common.ConnectionResult
import com.google.android.gms.common.GoogleApiAvailability
import com.google.android.gms.maps.CameraUpdateFactory
import com.google.android.gms.maps.GoogleMap
import com.google.android.gms.maps.MapView
import com.google.android.gms.maps.model.BitmapDescriptorFactory
import com.google.android.gms.maps.model.LatLng
import com.google.android.gms.maps.model.LatLngBounds
import com.google.android.gms.maps.model.MarkerOptions
import com.google.android.gms.maps.model.PolylineOptions
import io.flutter.embedding.android.FlutterActivity
import io.flutter.plugin.common.BinaryMessenger
import io.flutter.plugin.common.MethodChannel
import io.flutter.plugin.common.StandardMessageCodec
import io.flutter.plugin.platform.PlatformView
import io.flutter.plugin.platform.PlatformViewFactory

/** An optional Google basemap in the original map slot. Only verified,
 * short-lived route geometry is passed to this view, never credentials,
 * account identity, start codes or independently acquired device locations. */
class TripMapFactory(private val activity: FlutterActivity, private val messenger: BinaryMessenger)
    : PlatformViewFactory(StandardMessageCodec.INSTANCE) {
    override fun create(context: Context, viewId: Int, args: Any?): PlatformView =
        TripMapView(activity, messenger, viewId, args)
}

private data class RouteFrame(val points: List<LatLng>, val captain: LatLng,
    val target: LatLng, val top: Int, val bottom: Int, val expiry: Long)

private class TripMapView(private val activity: FlutterActivity, messenger: BinaryMessenger,
    viewId: Int, args: Any?) : PlatformView, DefaultLifecycleObserver {
    private val look = GlassMap(activity)
    private val root = FrameLayout(activity).apply { setBackgroundColor(look.ground) }
    private val handler = Handler(Looper.getMainLooper())
    private val channel = MethodChannel(messenger, "nuqla/trip-map/$viewId")
    private var view: MapView? = null
    private var map: GoogleMap? = null
    private var frame: RouteFrame? = null
    private var disposed = false
    private var started = false
    private var resumed = false
    private var cameraTarget: LatLng? = null
    private val expiry = Runnable { clear("الموقع أو المسار غير متاح") }
    private val loading = Runnable { clear("تعذر تحميل خريطة Google") }

    init {
        channel.setMethodCallHandler { call, reply ->
            if (disposed) { reply.success(false); return@setMethodCallHandler }
            when (call.method) {
                "update" -> {
                    val value = parse(call.arguments)
                    if (value == null) clear("الموقع أو المسار غير متاح")
                    else accept(value)
                    reply.success(value != null)
                }
                "clear" -> { clear("الموقع أو المسار غير متاح"); reply.success(null) }
                else -> reply.notImplemented()
            }
        }
        val initial = parse(args)
        if (!configured()) showMessage("خريطة Google غير مهيأة")
        else if (initial == null) showMessage("الموقع أو المسار غير متاح")
        else accept(initial)
    }

    private fun configured(): Boolean = try {
        val key = activity.packageManager.getApplicationInfo(activity.packageName,
            PackageManager.GET_META_DATA).metaData?.getString("com.google.android.geo.API_KEY")
        !key.isNullOrBlank() &&
            GoogleApiAvailability.getInstance().isGooglePlayServicesAvailable(activity) == ConnectionResult.SUCCESS
    } catch (_: Exception) { false }

    private fun coordinate(value: Any?): LatLng? {
        val pair = value as? List<*> ?: return null
        if (pair.size != 2) return null
        val lat = (pair[0] as? Number)?.toDouble() ?: return null
        val lon = (pair[1] as? Number)?.toDouble() ?: return null
        if (!lat.isFinite() || !lon.isFinite() || lat !in -90.0..90.0 || lon !in -180.0..180.0) return null
        return LatLng(lat, lon)
    }

    private fun parse(raw: Any?): RouteFrame? {
        val value = raw as? Map<*, *> ?: return null
        val points = value["points"] as? List<*> ?: return null
        if (points.size !in 2..10000) return null
        val geometry = points.map { coordinate(it) ?: return null }
        if (geometry.all { it == geometry.first() }) return null
        val captain = coordinate(value["captain"]) ?: return null
        val target = coordinate(value["target"]) ?: return null
        val top = (value["top"] as? Number)?.toInt() ?: return null
        val bottom = (value["bottom"] as? Number)?.toInt() ?: return null
        val expiry = (value["expiresAt"] as? Number)?.toLong() ?: return null
        val ttl = expiry - System.currentTimeMillis()
        if (top !in 0..200 || bottom !in 0..200 || ttl !in 1L..30000L) return null
        return RouteFrame(geometry, captain, target, top, bottom, expiry)
    }

    private fun showMessage(message: String) {
        root.removeAllViews()
        root.addView(TextView(activity).apply {
            text = message
            textSize = 14f
            setTextColor(look.words)
            gravity = Gravity.CENTER
            textDirection = View.TEXT_DIRECTION_RTL
        }, FrameLayout.LayoutParams(-1,-1))
    }

    private fun accept(next: RouteFrame) {
        if (disposed || !configured()) { clear("خريطة Google غير مهيأة"); return }
        if (!activity.lifecycle.currentState.isAtLeast(Lifecycle.State.RESUMED)) {
            clear("الموقع أو المسار غير متاح"); return
        }
        frame = next
        handler.removeCallbacks(expiry)
        handler.postDelayed(expiry, (next.expiry-System.currentTimeMillis()).coerceAtLeast(1))
        if (view == null) {
            try {
                val native = MapView(activity)
                view = native
                root.removeAllViews()
                root.addView(native, FrameLayout.LayoutParams(-1,-1))
                native.onCreate(null)
                activity.lifecycle.addObserver(this)
                handler.postDelayed(loading, 15000L)
                native.getMapAsync { google ->
                    if (disposed || view !== native) return@getMapAsync
                    map = google
                    look.dress(google)
                    google.uiSettings.isMapToolbarEnabled = false
                    google.uiSettings.isMyLocationButtonEnabled = false
                    google.uiSettings.isCompassEnabled = false
                    google.uiSettings.isZoomControlsEnabled = false
                    google.setOnMapLoadedCallback {
                        if (view === native) handler.removeCallbacks(loading)
                    }
                    render()
                }
            } catch (_: Exception) { clear("تعذر تحميل خريطة Google") }
        } else render()
    }

    private fun render() {
        val google = map ?: return
        val current = frame ?: return
        if (disposed || current.expiry <= System.currentTimeMillis()) {
            clear("الموقع أو المسار غير متاح"); return
        }
        try {
            val density = activity.resources.displayMetrics.density
            google.setPadding(0, (current.top*density).toInt(), 0, (current.bottom*density).toInt())
            google.clear()
            google.addPolyline(PolylineOptions().addAll(current.points)
                .color(look.route).width(5f*density))
            google.addMarker(MarkerOptions().position(current.captain).title("الكابتن")
                .icon(BitmapDescriptorFactory.defaultMarker(BitmapDescriptorFactory.HUE_CYAN)))
            google.addMarker(MarkerOptions().position(current.target).title("الوجهة الحالية")
                .icon(BitmapDescriptorFactory.defaultMarker(BitmapDescriptorFactory.HUE_GREEN)))
            if (cameraTarget != current.target) {
                cameraTarget = current.target
                val bounds = LatLngBounds.builder().apply {
                    current.points.forEach { include(it) }
                    include(current.captain); include(current.target)
                }.build()
                val native = view
                native?.post {
                    if (!disposed && view === native && frame === current) {
                        try { google.moveCamera(CameraUpdateFactory.newLatLngBounds(bounds, (28*density).toInt())) }
                        catch (_: Exception) { google.moveCamera(CameraUpdateFactory.newLatLngZoom(current.captain, 15f)) }
                    }
                }
            }
        } catch (_: Exception) { clear("تعذر عرض مسار الرحلة") }
    }

    override fun onStart(owner: LifecycleOwner) { if (!started) { view?.onStart(); started = true } }
    override fun onResume(owner: LifecycleOwner) { if (!resumed) { view?.onResume(); resumed = true } }
    override fun onPause(owner: LifecycleOwner) {
        // Never retain route coordinates across background lifecycle.
        clear("الموقع أو المسار غير متاح")
    }
    override fun onStop(owner: LifecycleOwner) { if (started) { view?.onStop(); started = false } }
    override fun onDestroy(owner: LifecycleOwner) { dispose() }

    private fun clear(message: String) {
        frame = null; cameraTarget = null
        handler.removeCallbacks(expiry); handler.removeCallbacks(loading)
        activity.lifecycle.removeObserver(this)
        try { map?.clear() } catch (_: Exception) {}
        map = null
        val native = view; view = null
        if (resumed) try { native?.onPause() } catch (_: Exception) {}
        if (started) try { native?.onStop() } catch (_: Exception) {}
        resumed = false; started = false
        try { native?.onDestroy() } catch (_: Exception) {}
        showMessage(message)
    }
    override fun getView(): View = root
    override fun dispose() {
        if (disposed) return
        disposed = true
        channel.setMethodCallHandler(null)
        clear("")
        root.removeAllViews()
    }
}
