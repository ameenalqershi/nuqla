package com.nuqla.nuqla_captain

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.location.Location
import android.location.LocationListener
import android.location.LocationManager
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.os.SystemClock
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

/** Precise GPS with an optional visible in-progress trip service lease. */
class MainActivity : FlutterActivity() {
    private val handler = Handler(Looper.getMainLooper())
    private val manager by lazy { getSystemService(Context.LOCATION_SERVICE) as LocationManager }
    private var permissionResult: MethodChannel.Result? = null
    private var fixResult: MethodChannel.Result? = null
    private var listener: LocationListener? = null
    private var resumed = false
    private var backgroundResult: MethodChannel.Result? = null
    private var backgroundUntil = 0L
    private var backgroundLease = 0L
    private var awaitingNotification = false

    private val timeout = Runnable { failFix("gps_timeout", "No fresh GPS observation") }

    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        flutterEngine.platformViewsController.registry.registerViewFactory(
            "nuqla/trip-map", com.nuqla.maps.TripMapFactory(this, flutterEngine.dartExecutor.binaryMessenger))
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "nuqla/captain/location")
            .setMethodCallHandler { call, result ->
                when (call.method) {
                    "authorize" -> authorize(result)
                    "read" -> read(result)
                    "startTripTracking" -> startTripTracking(call.argument<Number>("expiresAt")?.toLong() ?: 0L, result)
                    "tripTrackingActive" -> result.success(TripLocationService.isActive(this, backgroundLease))
                    "stopTripTracking" -> {
                        stopTripTracking()
                        result.success(null)
                    }
                    "cancel" -> {
                        failFix("cancelled", "Observation cancelled")
                        result.success(null)
                    }
                    else -> result.notImplemented()
                }
            }
    }

    private fun finePermission(): Boolean =
        checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED

    private fun authorize(result: MethodChannel.Result) {
        if (!resumed || permissionResult != null) {
            result.success(false)
            return
        }
        if (finePermission()) {
            result.success(true)
            return
        }
        permissionResult = result
        requestPermissions(arrayOf(Manifest.permission.ACCESS_FINE_LOCATION,
            Manifest.permission.ACCESS_COARSE_LOCATION), 7301)
    }

    private fun startTripTracking(until: Long, result: MethodChannel.Result) {
        if (!resumed || !finePermission() || until <= System.currentTimeMillis() || backgroundResult != null) {
            result.success(false)
            return
        }
        if (TripLocationService.isActive(this, backgroundLease)) {
            result.success(true)
            return
        }
        backgroundLease = 0L
        backgroundResult = result
        backgroundUntil = until
        if (Build.VERSION.SDK_INT >= 33 &&
            checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED) {
            awaitingNotification = true
            requestPermissions(arrayOf(Manifest.permission.POST_NOTIFICATIONS), 7302)
        } else launchTripTracking()
    }

    private fun launchTripTracking() {
        if (backgroundResult == null || awaitingNotification || !resumed || backgroundLease != 0L) return
        if (!TripLocationService.permitted(this) || backgroundUntil <= System.currentTimeMillis()) {
            finishBackground(false)
            return
        }
        val lease = TripLocationService.request(this, backgroundUntil)
        backgroundLease = lease
        if (lease == 0L) { finishBackground(false); return }
        val deadline = SystemClock.elapsedRealtime() + 4_000L
        fun check() {
            if (backgroundResult == null || backgroundLease != lease) return
            if (TripLocationService.isActive(this, lease)) finishBackground(true)
            else if (SystemClock.elapsedRealtime() >= deadline) {
                TripLocationService.revoke(this, lease)
                backgroundLease = 0L
                finishBackground(false)
            } else handler.postDelayed({ check() }, 50L)
        }
        check()
    }

    private fun finishBackground(ok: Boolean) {
        val pending = backgroundResult
        backgroundResult = null
        backgroundUntil = 0L
        awaitingNotification = false
        pending?.success(ok)
    }

    private fun stopTripTracking() {
        TripLocationService.revoke(this, backgroundLease)
        backgroundLease = 0L
        finishBackground(false)
        if (!resumed) failFix("background_inactive", "Trip tracking stopped")
    }

    private fun canRead(): Boolean = resumed || TripLocationService.isActive(this, backgroundLease)

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (requestCode == 7301) {
            permissionResult?.success(finePermission())
            permissionResult = null
        } else if (requestCode == 7302 && backgroundResult != null) {
            awaitingNotification = false
            if (!TripLocationService.permitted(this)) finishBackground(false)
            else launchTripTracking()
        }
    }

    @Suppress("MissingPermission", "DEPRECATION")
    private fun read(result: MethodChannel.Result) {
        if (!finePermission()) {
            result.error("permission_denied", "Precise location permission required", null)
            return
        }
        if (!canRead()) {
            result.error("background_inactive", "No visible trip location service", null)
            return
        }
        if (!manager.isProviderEnabled(LocationManager.GPS_PROVIDER)) {
            result.error("gps_unavailable", "Precise GPS is required", null)
            return
        }
        if (!resumed && !TripLocationService.touch(this)) {
            result.error("background_inactive", "Trip tracking stopped", null)
            return
        }
        if (resumed && TripLocationService.isActive(this, backgroundLease)) TripLocationService.touch(this)
        if (fixResult != null) {
            result.error("busy", "GPS request already active", null)
            return
        }
        fixResult = result
        val callback = object : LocationListener {
            override fun onLocationChanged(location: Location) {
                val ageNanos = SystemClock.elapsedRealtimeNanos() - location.elapsedRealtimeNanos
                if (!canRead() || !finePermission() || location.isFromMockProvider ||
                    location.provider != LocationManager.GPS_PROVIDER || !location.hasAccuracy() ||
                    ageNanos < 0 || ageNanos > 3_000_000_000L) return
                val response = mutableMapOf<String, Any>(
                    "latitude" to location.latitude, "longitude" to location.longitude,
                    "accuracy" to location.accuracy.toDouble(), "timeMillis" to location.time
                )
                if (location.hasBearing()) response["bearing"] = location.bearing.toDouble()
                if (location.hasSpeed()) response["speed"] = location.speed.toDouble()
                val pending = fixResult
                clearFix()
                pending?.success(response)
            }
            override fun onProviderDisabled(provider: String) {
                failFix("gps_unavailable", "GPS disabled")
            }
            override fun onProviderEnabled(provider: String) {}
            override fun onStatusChanged(provider: String?, status: Int, extras: Bundle?) {}
        }
        listener = callback
        try {
            manager.requestLocationUpdates(LocationManager.GPS_PROVIDER, 0L, 0f, callback, Looper.getMainLooper())
            handler.postDelayed(timeout, 8000L)
        } catch (_: Exception) {
            failFix("gps_unavailable", "GPS observation unavailable")
        }
    }

    private fun clearFix() {
        handler.removeCallbacks(timeout)
        listener?.let { try { manager.removeUpdates(it) } catch (_: SecurityException) { } }
        listener = null
        fixResult = null
    }
    private fun failFix(code: String, message: String) {
        val pending = fixResult
        clearFix()
        pending?.error(code, message, null)
    }
    override fun onResume() {
        super.onResume()
        resumed = true
        launchTripTracking()
    }
    override fun onPause() {
        resumed = false
        if (!TripLocationService.isActive(this, backgroundLease))
            failFix("cancelled", "App is not in foreground")
        super.onPause()
    }
    override fun onDestroy() {
        stopTripTracking()
        failFix("cancelled", "Activity destroyed")
        permissionResult?.success(false)
        permissionResult = null
        super.onDestroy()
    }
}
