package app.opusagent.mobile;

import android.Manifest;
import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Color;
import android.hardware.Camera;
import android.os.*;
import android.view.*;
import android.widget.*;
import com.google.zxing.*;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;
import java.util.concurrent.Executors;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.atomic.AtomicBoolean;

@SuppressWarnings("deprecation")
public final class Scan extends Activity implements SurfaceHolder.Callback {
    private SurfaceView preview;
    private Camera camera;
    private final AtomicBoolean busy=new AtomicBoolean();
    private final ExecutorService worker=Executors.newSingleThreadExecutor();

    protected void onCreate(Bundle state) {
        super.onCreate(state);
        if(checkSelfPermission(Manifest.permission.CAMERA)!=PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[]{Manifest.permission.CAMERA},1);
        else show();
    }
    public void onRequestPermissionsResult(int code,String[] p,int[] result){
        if(result.length>0 && result[0]==PackageManager.PERMISSION_GRANTED) show();
        else fail();
    }
    void fail(){
        Toast.makeText(this,"Sem acesso à câmera. Use Colar código.",Toast.LENGTH_LONG).show();
        finish();
    }
    void show(){
        FrameLayout root=new FrameLayout(this);
        preview=new SurfaceView(this);
        preview.getHolder().addCallback(this);
        root.addView(preview);
        TextView info=new TextView(this);
        info.setText("Escaneie o QR do Alvis no computador\nToque para cancelar");
        info.setGravity(Gravity.CENTER);
        info.setTextSize(17);
        info.setBackgroundColor(0xcd101010);
        info.setTextColor(Color.WHITE);
        info.setPadding(24,70,24,70);
        info.setOnClickListener(v->finish());
        root.addView(info,new FrameLayout.LayoutParams(-1,-2,Gravity.BOTTOM));
        setContentView(root);
    }
    public void surfaceCreated(SurfaceHolder h){open();}
    public void surfaceChanged(SurfaceHolder h,int f,int w,int height){}
    public void surfaceDestroyed(SurfaceHolder h){release();}
    protected void onResume(){super.onResume();open();}
    protected void onPause(){release();super.onPause();}
    protected void onDestroy(){worker.shutdownNow();super.onDestroy();}
    void release(){
        if(camera!=null){camera.setPreviewCallback(null);camera.release();camera=null;}
    }
    void open(){
        if(preview==null||camera!=null||!preview.getHolder().getSurface().isValid())return;
        try{
            camera=Camera.open();
            Camera.Parameters params=camera.getParameters();
            if(params.getSupportedFocusModes().contains("continuous-picture"))params.setFocusMode("continuous-picture");
            Camera.Size best=params.getPreviewSize();
            for(Camera.Size s:params.getSupportedPreviewSizes())
                if(Math.abs(s.width-1280)<Math.abs(best.width-1280))best=s;
            params.setPreviewSize(best.width,best.height);
            camera.setParameters(params);
            int w=best.width, h=best.height;
            camera.setDisplayOrientation(90);
            camera.setPreviewDisplay(preview.getHolder());
            camera.setPreviewCallback((data,source)->{
                if(!busy.compareAndSet(false,true))return;
                worker.execute(()->{
                    try{
                        LuminanceSource frame=new PlanarYUVLuminanceSource(data,w,h,0,0,w,h,false);
                        Result r=new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(frame)));
                        runOnUiThread(()->{
                            if(camera!=source)return;
                            setResult(RESULT_OK,new Intent().putExtra("qr",r.getText()));
                            finish();
                        });
                    }catch(ReaderException | RuntimeException ignored){}
                    finally {busy.set(false);}
                });
            });
            camera.startPreview();
        }catch(Exception e){release();fail();}
    }
}
