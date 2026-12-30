package com.nuqla.nuqla_captain

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.SystemClock

/**
 * Visible, bounded process lease for the existing session-bound GPS publisher.
 * No token, coordinates, trip identity, disk state or autonomous restart.
 * The Activity/Flutter engine owns acquisition and network delivery.
 */
class TripLocationService : Service() {
    companion object {
        private const val CHANNEL = "nuqla_active_trip_location"
        private const val NOTIFICATION = 7303
        private const val STOP = "com.nuqla.nuqla_captain.STOP_TRIP_LOCATION"
        private const val LEASE_MS = 45_000L
        @Volatile private var requested = 0L
        @Volatile private var active = 0L
        @Volatile private var expiry = 0L
        @Volatile private var lastRead = 0L
        private var nextLease = 0L

        // Called on main thread only; service is deliberately in same process.
        fun request(context: Context, until: Long): Long {
            if (until <= System.currentTimeMillis()) return 0L
            val lease = ++nextLease
            requested = lease
            active = 0L
            val intent = Intent(context, TripLocationService::class.java)
                .putExtra("lease", lease).putExtra("expires", until)
            return try {
                if (Build.VERSION.SDK_INT >= 26) context.startForegroundService(intent)
                else context.startService(intent)
                lease
            } catch (_: Exception) {
                if (requested == lease) requested = 0L
                0L
            }
        }

        fun permitted(context: Context): Boolean {
            val notifications = context.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            return context.checkSelfPermission(Manifest.permission.ACCESS_FINE_LOCATION) == PackageManager.PERMISSION_GRANTED &&
                (Build.VERSION.SDK_INT < 33 ||
                    context.checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) == PackageManager.PERMISSION_GRANTED) &&
                (Build.VERSION.SDK_INT < 24 || notifications.areNotificationsEnabled()) &&
                (Build.VERSION.SDK_INT < 26 || notifications.getNotificationChannel(CHANNEL)?.importance != NotificationManager.IMPORTANCE_NONE)
        }

        fun isActive(context: Context, lease: Long = requested): Boolean =
            lease != 0L && requested == lease && active == lease &&
                System.currentTimeMillis() < expiry &&
                SystemClock.elapsedRealtime() - lastRead < LEASE_MS && permitted(context)

        fun touch(context: Context): Boolean {
            if (!isActive(context)) return false
            lastRead = SystemClock.elapsedRealtime()
            return true
        }

        fun revoke(context: Context, lease: Long = requested) {
            if (lease == 0L || requested != lease) return
            requested = 0L
            active = 0L
            context.stopService(Intent(context, TripLocationService::class.java))
        }
    }

    private val handler = Handler(Looper.getMainLooper())
    private var ownedLease = 0L
    private var lock: PowerManager.WakeLock? = null
    private val watchdog = object : Runnable {
        override fun run() {
            if (!isActive(this@TripLocationService, ownedLease)) {
                shutdown()
                return
            }
            // Bounded CPU lease, released when the service or active read
            // lease ends; never hold indefinitely on a suspended isolate.
            try {
                lock?.let {
                    if (it.isHeld) it.release()
                    it.acquire(15_000L)
                }
            } catch (_: Exception) {
                shutdown()
                return
            }
            handler.postDelayed(this, 5_000L)
        }
    }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == STOP) {
            val lease = intent.getLongExtra("lease", 0L)
            if (lease == ownedLease) shutdown()
            return START_NOT_STICKY
        }
        val lease = intent?.getLongExtra("lease", 0L) ?: 0L
        val until = intent?.getLongExtra("expires", 0L) ?: 0L
        if (lease == 0L || requested != lease || until <= System.currentTimeMillis() || !permitted(this)) {
            // Do not restart tracking after process death or permission loss.
            shutdown()
            return START_NOT_STICKY
        }
        try {
            val manager = getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
            if (Build.VERSION.SDK_INT >= 26) {
                manager.createNotificationChannel(NotificationChannel(
                    CHANNEL, "تتبع الرحلة الجارية", NotificationManager.IMPORTANCE_LOW
                ).apply { description = "إشعار استخدام الموقع أثناء الرحلة فقط" })
            }
            if (!permitted(this)) {
                shutdown()
                return START_NOT_STICKY
            }
            val stop = PendingIntent.getService(this, NOTIFICATION,
                Intent(this, TripLocationService::class.java).setAction(STOP).putExtra("lease", lease),
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
            val open = PendingIntent.getActivity(this, NOTIFICATION,
                Intent(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),
                PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_IMMUTABLE)
            @Suppress("DEPRECATION")
            val builder = if (Build.VERSION.SDK_INT >= 26) Notification.Builder(this, CHANNEL)
                else Notification.Builder(this).setPriority(Notification.PRIORITY_LOW)
            val notification = builder
                .setSmallIcon(R.drawable.ic_notice)
                .setColor(getColor(R.color.faid_orange))
                .setContentTitle("فائد: الرحلة الجارية")
                .setContentText("يُستخدم موقعك لقياس الرحلة حتى عند قفل الشاشة.")
                .setContentIntent(open)
                .setOngoing(true)
                .setOnlyAlertOnce(true)
                .addAction(Notification.Action.Builder(android.R.drawable.ic_menu_close_clear_cancel,
                    "إيقاف تتبع الخلفية", stop).build())
                .build()
            if (Build.VERSION.SDK_INT >= 29)
                startForeground(NOTIFICATION, notification, ServiceInfo.FOREGROUND_SERVICE_TYPE_LOCATION)
            else startForeground(NOTIFICATION, notification)
            ownedLease = lease
            expiry = until
            lastRead = SystemClock.elapsedRealtime()
            active = lease
            if (lock == null) {
                val power = getSystemService(Context.POWER_SERVICE) as PowerManager
                lock = power.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "nuqla:active-trip-location")
                    .apply { setReferenceCounted(false) }
            }
            handler.removeCallbacks(watchdog)
            handler.post(watchdog)
        } catch (_: Exception) {
            shutdown()
        }
        return START_NOT_STICKY
    }

    private fun shutdown() {
        if (requested == ownedLease || ownedLease == 0L) {
            requested = 0L
            active = 0L
        }
        handler.removeCallbacks(watchdog)
        lock?.let { if (it.isHeld) it.release() }
        @Suppress("DEPRECATION")
        stopForeground(true)
        stopSelf()
    }

    override fun onTaskRemoved(rootIntent: Intent?) {
        shutdown()
        super.onTaskRemoved(rootIntent)
    }

    override fun onDestroy() {
        if (active == ownedLease) active = 0L
        if (requested == ownedLease) requested = 0L
        handler.removeCallbacks(watchdog)
        lock?.let { if (it.isHeld) it.release() }
        lock = null
        super.onDestroy()
    }
}
