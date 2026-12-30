# Keep JavascriptInterface methods intact
-keepattributes JavascriptInterface
-keepclassmembers class com.yunxiao.pcbutler.ConsoleActivity$YxNativeBridge {
    @android.webkit.JavascriptInterface <methods>;
}
