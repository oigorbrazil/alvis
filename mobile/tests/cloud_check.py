"""Live encrypted transport test. Uses a disposable key pair, fake devices and fake runner.
Does not sign in or change account data. Only a publishable project key is needed.
"""
from pathlib import Path
import json
import os
import subprocess
import sys
import tempfile
import time

here = Path(__file__).resolve().parent
sys.path.insert(0, str(here.parent))
import test_bridge
import bridge
from internet import Internet

class Fake:
    def service(self):
        return json.loads((bridge.ROOT/'skills/coding/assets/opus-account.json').read_text())

    def session(self):
        return {"device":"pc","user":{"id":"user"}}

    def mine(self,path,*args):
        if args:
            return {}
        return [dict(id="pc", user_id="user"), self.phone]


def run():
    test = test_bridge.MobileTest('test_pairing')
    test.setUp()
    test.setup_mobile()
    java = Path(os.environ['JAVA_HOME'])/'bin'
    cp = os.pathsep.join([os.environ["JSON_JAR"],str(Path.home()/".opus-android-signing/nv-2.14.jar")])
    src = here.parent/"android"
    account = Fake()
    with tempfile.TemporaryDirectory() as folder:
        # JDK equivalent of Android URL_SAFE | NO_WRAP
        shim = Path(folder)/"Base64.java"
        shim.write_text("""package android.util;
            public class Base64 {
                public static int URL_SAFE=8, NO_WRAP=2;
                public static String encodeToString(byte[] b,int f){return java.util.Base64.getUrlEncoder().encodeToString(b);}
                public static byte[] decode(String s,int f){return java.util.Base64.getUrlDecoder().decode(s);}
            }""")
        old = (here/"ClientCheck.java").read_text()
        client = Path(folder)/"CloudCheck.java"
        client.write_text(old[:old.index("        String code")].replace("ClientCheck","CloudCheck")+"""
        java.security.KeyPair pair=CloudLink.generate();
        System.out.println(CloudLink.point(pair.getPublic()));
        JSONObject config=new JSONObject(new Scanner(System.in).nextLine());
        CloudLink pc=new CloudLink(config.getString("url"),config.getString("key"),"user","pc","phone",pair,config.getString("pub"),()->{});
        """ + old[old.index("        JSONObject catalog"):].replace("TLS, pair","Realtime, ECDH, AES-GCM"))
        subprocess.run([java/"javac","-encoding","UTF-8","-cp",cp,"-d",folder,shim,client,src/"CloudLink.java",src/"Remote.java"], check=True)
        proc = subprocess.Popen([java/"java","-cp",cp+os.pathsep+folder,"app.opusagent.mobile.CloudCheck"],
                                stdin=subprocess.PIPE,stdout=subprocess.PIPE,text=True)
        account.phone = dict(id="phone",user_id="user",system="Android|op1|"+proc.stdout.readline().strip())
        server = Internet(test.api,account,"user","pc",account.phone)
        server.start()
        try:
            for _ in range(100):
                if server.status.startswith("Disponível"):
                    break
                time.sleep(.1)
            assert server.status.startswith("Disponível"), server.status
            output,_ = proc.communicate(json.dumps(dict(account.service(),pub=server.channel.public))+"\n",timeout=60)
            print(output)
            assert proc.returncode==0 and "OK" in output
        finally:
            if proc.poll() is None:
                proc.kill()
            server.end()
            server.join(3)
            test.doCleanups()


if __name__=="__main__":
    run()
