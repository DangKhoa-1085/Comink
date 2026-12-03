package com.comink.comink_mobile

import android.media.AudioAttributes
import android.media.MediaPlayer
import io.flutter.embedding.android.FlutterActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

class MainActivity : FlutterActivity() {
    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)

        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "comink/sound")
            .setMethodCallHandler { call, result ->
                if (call.method == "playMessageSound") {
                    result.success(playMarimbaAlert())
                } else {
                    result.notImplemented()
                }
            }
    }

    private fun playMarimbaAlert(): Boolean {
        return try {
            val afd = resources.openRawResourceFd(R.raw.comink_marimba) ?: return false
            val player = MediaPlayer()
            player.setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_NOTIFICATION)
                    .setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION)
                    .build()
            )
            player.setDataSource(afd.fileDescriptor, afd.startOffset, afd.length)
            afd.close()
            player.setOnCompletionListener { mp -> mp.release() }
            player.setOnErrorListener { mp, _, _ ->
                mp.release()
                true
            }
            player.prepare()
            player.start()
            true
        } catch (_: Exception) {
            false
        }
    }
}
