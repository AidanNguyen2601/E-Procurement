package vn.eprocurement.eprocurement_mobile

import android.content.Intent
import android.content.pm.ApplicationInfo
import android.os.Bundle
import android.view.WindowManager
import io.flutter.embedding.android.FlutterFragmentActivity
import io.flutter.embedding.engine.FlutterEngine
import io.flutter.plugin.common.MethodChannel

// FlutterFragmentActivity: bắt buộc để hộp thoại vân tay / khuôn mặt (local_auth) hiện được.
class MainActivity : FlutterFragmentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        // Chứng từ là dữ liệu nghiệp vụ: chặn chụp màn hình và ẩn nội dung ở màn hình ứng dụng gần đây.
        // Bản chạy thử (debug) vẫn chụp được để kiểm thử.
        val debuggable = (applicationInfo.flags and ApplicationInfo.FLAG_DEBUGGABLE) != 0
        if (!debuggable) window.setFlags(WindowManager.LayoutParams.FLAG_SECURE, WindowManager.LayoutParams.FLAG_SECURE)
    }

    // Chia sẻ văn bản qua hộp chọn ứng dụng của Android (không cần thư viện ngoài).
    override fun configureFlutterEngine(flutterEngine: FlutterEngine) {
        super.configureFlutterEngine(flutterEngine)
        MethodChannel(flutterEngine.dartExecutor.binaryMessenger, "vn.eprocurement/share").setMethodCallHandler { call, result ->
            if (call.method == "text") {
                val send = Intent(Intent.ACTION_SEND).apply {
                    type = "text/plain"
                    putExtra(Intent.EXTRA_SUBJECT, call.argument<String>("subject"))
                    putExtra(Intent.EXTRA_TEXT, call.argument<String>("text"))
                }
                startActivity(Intent.createChooser(send, null))
                result.success(null)
            } else result.notImplemented()
        }
    }
}
