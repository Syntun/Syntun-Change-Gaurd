package org.syntun.guard;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.webkit.*;
import androidx.webkit.WebViewAssetLoader;

public final class MainActivity extends Activity {
    private WebView view;
    private ReleaseInstaller updater;
    private String pendingBackup;
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        view = new WebView(this);
        view.setBackgroundColor(0xff101923);
        view.setOnApplyWindowInsetsListener((v,i)->{
            v.setPadding(i.getSystemWindowInsetLeft(),i.getSystemWindowInsetTop(),
                         i.getSystemWindowInsetRight(),i.getSystemWindowInsetBottom());
            return i.consumeSystemWindowInsets();
        });
        WebViewAssetLoader assets = new WebViewAssetLoader.Builder().addPathHandler(
                "/assets/", new WebViewAssetLoader.AssetsPathHandler(this)).build();
        view.getSettings().setJavaScriptEnabled(true);
        view.getSettings().setDomStorageEnabled(true);
        view.getSettings().setAllowFileAccess(false);
        view.getSettings().setAllowContentAccess(false);
        view.setWebViewClient(new WebViewClient() {
            public WebResourceResponse shouldInterceptRequest(WebView v,WebResourceRequest r){ return assets.shouldInterceptRequest(r.getUrl()); }
            public boolean shouldOverrideUrlLoading(WebView v,WebResourceRequest r){ return true; }
        });
        androidx.webkit.ServiceWorkerControllerCompat controller = androidx.webkit.ServiceWorkerControllerCompat.getInstance();
        controller.setServiceWorkerClient(new androidx.webkit.ServiceWorkerClientCompat(){
            public WebResourceResponse shouldInterceptRequest(WebResourceRequest r){return assets.shouldInterceptRequest(r.getUrl());}
        });
        view.setWebChromeClient(new WebChromeClient());
        view.addJavascriptInterface(new Object(){
            @JavascriptInterface public void share(String text){runOnUiThread(()->startActivity(Intent.createChooser(new Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_TEXT,text),"اشتراک")));}
            @JavascriptInterface public void backup(String json){runOnUiThread(()->{
                pendingBackup=json;
                startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT).setType("application/json").putExtra(Intent.EXTRA_TITLE,"Syntun-catalog.json").addCategory(Intent.CATEGORY_OPENABLE),11);
            });}
            @JavascriptInterface public void restore(){runOnUiThread(()->startActivityForResult(new Intent(Intent.ACTION_OPEN_DOCUMENT).setType("*/*").addCategory(Intent.CATEGORY_OPENABLE),12));}
            @JavascriptInterface public void release(){runOnUiThread(()->startActivity(new Intent(Intent.ACTION_VIEW,Uri.parse("https://github.com/Syntun/Syntun-Change-Gaurd/releases/latest"))));}
        },"Syntun");
        updater = new ReleaseInstaller(this, view);
        view.addJavascriptInterface(updater, "Installer");
        setContentView(view);
        view.loadUrl("https://appassets.androidplatform.net/assets/index.html");
    }
    @Override protected void onActivityResult(int request,int result,Intent data){
        super.onActivityResult(request,result,data);
        if(request==31){updater.openInstaller(false);return;}
        if(result!=RESULT_OK || data==null || data.getData()==null){pendingBackup=null;return;}
        try{
            if(request==11 && pendingBackup!=null){
                try(java.io.OutputStream out=getContentResolver().openOutputStream(data.getData(),"wt")){
                    out.write(pendingBackup.getBytes("UTF-8"));
                } finally {pendingBackup=null;}
            } else if(request==12){
                try(java.io.InputStream in=getContentResolver().openInputStream(data.getData())){
                    java.io.ByteArrayOutputStream buf=new java.io.ByteArrayOutputStream();
                    byte[] block=new byte[8192];int count;
                    while((count=in.read(block))!=-1){if(buf.size()+count>10*1024*1024)throw new java.io.IOException();buf.write(block,0,count);}
                    String js="window.restoreCatalog("+org.json.JSONObject.quote(buf.toString("UTF-8"))+")";
                    view.evaluateJavascript(js,null);
                }
            }
        } catch(Exception e){android.widget.Toast.makeText(this,"خواندن یا نوشتن فایل انجام نشد.",android.widget.Toast.LENGTH_LONG).show();}
    }
}
