"""Use the actual Java transport with the fake worker. No LAN listener or real account."""
from pathlib import Path
import os, subprocess, sys, tempfile
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import test_bridge
import bridge

test=test_bridge.MobileTest('test_pairing')
test.setUp()
test.setup_mobile()
from unittest.mock import patch
vault=test.home/'vault'
vault.mkdir()
isolated=patch("knowledge_library.brain.brain_path",return_value=vault)
isolated.start()
test.addCleanup(isolated.stop)
test.api.permissions={"notes"}
server=bridge.Server('127.0.0.1',test.api)
server.start()
try:
    java=Path(os.environ['JAVA_HOME'])/'bin'
    jar=Path(os.environ['JSON_JAR']).resolve()
    with tempfile.TemporaryDirectory() as folder:
        # Keep the production client's rejection of loopback in the APK.
        transport=(bridge.ROOT/'mobile/android/Remote.java').read_text(encoding='utf8')
        src=Path(folder)/'Remote.java'
        src.write_text(transport.replace("ip.isSiteLocalAddress()", "ip.isLoopbackAddress()"),encoding='utf8')
        subprocess.run([java/'javac','-encoding','UTF-8','-cp',jar,'-d',folder,src,Path(__file__).with_name('ClientCheck.java')],check=True)
        subprocess.run([java/'java','-cp',str(jar)+os.pathsep+folder,'app.opusagent.mobile.ClientCheck'],
                       input=server.code+'\n',text=True,check=True,timeout=45)
finally:
    server.end()
    test.doCleanups()
