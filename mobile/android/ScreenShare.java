package app.opusagent.mobile;

import android.app.*;
import android.content.*;
import android.graphics.*;
import android.hardware.display.*;
import android.media.Image;
import android.media.ImageReader;
import android.media.projection.*;
import android.os.*;
import android.util.Base64;
import android.util.DisplayMetrics;
import android.view.WindowManager;
import android.widget.Toast;
import java.io.ByteArrayOutputStream;
import java.util.concurrent.*;
import java.util.concurrent.atomic.AtomicBoolean;
import org.json.JSONObject;

/** A user-approved, view-only stream. No files, recording, audio or input access. */
public final class ScreenShare extends Service {
    static final String CHANNEL="alvis-screen";
    static final int NOTICE=481;
    static final class Offer {
        final CloudLink link;
        final String ticket, name;
        Offer(CloudLink link, String ticket, String name){
            this.link=link;this.ticket=ticket;this.name=name;
        }
    }
    // Only the foreground Activity can prepare a session. Neither token is persisted.
    static Offer pending;
    static volatile String destination="";
    private Offer sharing;
    private MediaProjection projection;
    private VirtualDisplay display;
    private volatile ImageReader reader;
    private final Handler ui=new Handler(Looper.getMainLooper());
    private HandlerThread pixels;
    private Handler capture;
    private final ScheduledExecutorService io=Executors.newSingleThreadScheduledExecutor();
    private final AtomicBoolean busy=new AtomicBoolean();
    private volatile boolean ended;
    private volatile long lastSent;
    private String lastImage;
    private int width,height,density;

    @Override public IBinder onBind(Intent intent){return null;}
    static void stop(Context app){
        pending=null;
        destination="";
        app.stopService(new Intent(app,ScreenShare.class));
    }
    private void fail(){
        ui.post(()->{
            if(ended)return;
            Toast.makeText(this,"Transmissão encerrada. Para tentar de novo, abra Ver tela no PC.",Toast.LENGTH_LONG).show();
            stopSelf();
        });
    }
    @Override public int onStartCommand(Intent intent,int flags,int id){
        if(intent==null || "stop".equals(intent.getAction())){
            stopSelf();return START_NOT_STICKY;
        }
        if(sharing!=null)return START_NOT_STICKY;
        sharing=pending;pending=null;
        if(sharing==null){stopSelf();return START_NOT_STICKY;}
        try{
            NotificationManager nm=getSystemService(NotificationManager.class);
            if(Build.VERSION.SDK_INT>=26)
                nm.createNotificationChannel(new NotificationChannel(CHANNEL,"Transmissão de tela",NotificationManager.IMPORTANCE_LOW));
            Notification.Builder note=Build.VERSION.SDK_INT>=26?new Notification.Builder(this,CHANNEL):new Notification.Builder(this);
            PendingIntent button=PendingIntent.getService(this,0,new Intent(this,ScreenShare.class).setAction("stop"),
                PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT);
            if(Build.VERSION.SDK_INT>=31)note.setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE);
            startForeground(NOTICE,note.setSmallIcon(android.R.drawable.ic_menu_view).setOngoing(true)
                .setContentTitle("Alvis · Tela compartilhada").setContentText("Transmitindo para "+sharing.name)
                .setContentIntent(PendingIntent.getActivity(this,1,new Intent(this,Main.class).addFlags(Intent.FLAG_ACTIVITY_SINGLE_TOP),
                    PendingIntent.FLAG_IMMUTABLE|PendingIntent.FLAG_UPDATE_CURRENT))
                .addAction(android.R.drawable.ic_media_pause,"Parar",button).build());
            Intent consent=intent.getParcelableExtra("consent");
            projection=getSystemService(MediaProjectionManager.class).getMediaProjection(Activity.RESULT_OK,consent);
            pixels=new HandlerThread("AlvisScreen");pixels.start();capture=new Handler(pixels.getLooper());
            projection.registerCallback(new MediaProjection.Callback(){
                @Override public void onStop(){stopSelf();}
                @Override public void onCapturedContentResize(int w,int h){
                    if(!ended && w>0 && h>0)try{resize(w,h);}catch(RuntimeException e){fail();}
                }
            }, ui);
            destination=sharing.name;
            dimensions();
            capture.post(this::frame);
            lastSent=SystemClock.elapsedRealtime();
            io.scheduleWithFixedDelay(()->{
                if(!ended && SystemClock.elapsedRealtime()-lastSent>2500 && busy.compareAndSet(false,true))
                    send("");
            },3,2,TimeUnit.SECONDS);
        }catch(Exception e){fail();}
        return START_NOT_STICKY;
    }
    void dimensions(){
        DisplayMetrics metrics=new DisplayMetrics();
        getSystemService(WindowManager.class).getDefaultDisplay().getRealMetrics(metrics);
        density=metrics.densityDpi;
        resize(metrics.widthPixels,metrics.heightPixels);
    }
    @Override public void onConfigurationChanged(android.content.res.Configuration c){
        super.onConfigurationChanged(c);
        if(Build.VERSION.SDK_INT<34 && display!=null && !ended)try{dimensions();}catch(RuntimeException e){fail();}
    }
    void resize(int w,int h){
        float scale=Math.min(1f,1152f/Math.max(w,h));
        int x=Math.max(1,Math.round(w*scale)),y=Math.max(1,Math.round(h*scale));
        if(x==width && y==height)return;
        width=x;height=y;
        ImageReader previous=reader;
        reader=ImageReader.newInstance(x,y,PixelFormat.RGBA_8888,3);
        if(previous!=null){
            capture.post(previous::close);
        }
        if(display==null){
            display=projection.createVirtualDisplay("Alvis",x,y,density,DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR,reader.getSurface(),null,null);
            if(display==null)throw new IllegalStateException();
        }else{
            display.resize(x,y,density);
            display.setSurface(reader.getSurface());
        }
    }
    // Pull the newest image only when the network can accept it. A static screen
    // may have no further callbacks after its last visible change.
    void frame(){
        if(ended)return;
        if(!busy.compareAndSet(false,true)){capture.postDelayed(this::frame,70);return;}
        capture.postDelayed(this::frame,250);
        try(Image image=reader.acquireLatestImage()){
            if(image==null || ended){busy.set(false);return;}
            Image.Plane plane=image.getPlanes()[0];
            int w=image.getWidth(),h=image.getHeight(), stride=plane.getRowStride();
            if(plane.getPixelStride()!=4)throw new IllegalStateException();
            java.nio.ByteBuffer src=plane.getBuffer();
            Bitmap bitmap=Bitmap.createBitmap(w,h,Bitmap.Config.ARGB_8888);
            try{
                if(stride==w*4)bitmap.copyPixelsFromBuffer(src);
                else {
                    java.nio.ByteBuffer packed=java.nio.ByteBuffer.allocateDirect(w*h*4);
                    for(int i=0;i<h;i++){
                        src.limit(i*stride+w*4);src.position(i*stride);packed.put(src);
                    }
                    packed.flip();bitmap.copyPixelsFromBuffer(packed);
                }
                ByteArrayOutputStream out=new ByteArrayOutputStream();
                for(int q:new int[]{66,43,25}){
                    out.reset();bitmap.compress(Bitmap.CompressFormat.JPEG,q,out);
                    if(out.size()<=66000)break;
                }
                if(out.size()>66000){
                    Bitmap small=Bitmap.createScaledBitmap(bitmap,Math.max(1,w/2),Math.max(1,h/2),true);
                    out.reset();small.compress(Bitmap.CompressFormat.JPEG,30,out);small.recycle();
                }
                if(out.size()>66000)throw new IllegalStateException();
                String jpeg=Base64.encodeToString(out.toByteArray(),Base64.NO_WRAP);
                if(jpeg.equals(lastImage)){busy.set(false);return;}
                lastImage=jpeg;
                if(!ended)io.execute(()->send(jpeg));
            }finally{bitmap.recycle();}
        }catch(RuntimeException e){if(!ended)fail();}
    }
    void send(String jpeg){
        try{
            if(ended)return;
            JSONObject result=sharing.link.call(Main.obj("action","phone-screen","op","frame","ticket",sharing.ticket,"jpeg",jpeg));
            if(!result.optBoolean("ok"))throw new IllegalStateException();
            lastSent=SystemClock.elapsedRealtime();
        }catch(Exception e){fail();}
        finally{busy.set(false);}
    }
    @Override public void onDestroy(){
        ended=true;destination="";
        if(display!=null)display.release();
        if(reader!=null)capture.post(()->{reader.close();lastImage=null;});
        if(pixels!=null)pixels.quitSafely();
        if(projection!=null)projection.stop();
        if(sharing!=null){
            Offer done=sharing;
            io.execute(()->{
                try{if(done.link.socket!=null)done.link.call(Main.obj("action","phone-screen","op","stop","ticket",done.ticket));}
                catch(Exception ignored){}finally{done.link.close();}
            });
        }
        io.shutdown();
        stopForeground(true);super.onDestroy();
    }
}
