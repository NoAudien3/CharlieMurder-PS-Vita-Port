# Fake home network for router tests. Modes: tv+router (chunked), tv-only, natpmp, none. STUN server always on 127.0.0.1:13478.
import socket, threading, http.server, sys, struct
mode=sys.argv[1]
def ssdp():
    s=socket.socket(socket.AF_INET,socket.SOCK_DGRAM); s.bind(('127.0.0.1',19000))
    while True:
        d,a=s.recvfrom(2048)
        if b'M-SEARCH' not in d or mode in ('natpmp','none'): continue
        if b'rootdevice' in d or mode=='tv-only':
            s.sendto(b'HTTP/1.1 200 OK\r\nLOCATION: http://127.0.0.1:18080/tv.xml\r\n\r\n',a)
        if mode=='tv+router':
            s.sendto(b'HTTP/1.1 200 OK\r\nLOCATION: http://127.0.0.1:18080/tv.xml\r\n\r\n',a)  # TV answers first, even to IGD search (buggy devices do)
            s.sendto(b'HTTP/1.1 200 OK\r\nLocation: http://127.0.0.1:18080/igd.xml\r\n\r\n',a)
TV=b'<root><device><deviceType>urn:schemas-upnp-org:device:MediaRenderer:1</deviceType><friendlyName>Living Room TV</friendlyName></device></root>'
IGD=b'<root><device><deviceType>urn:schemas-upnp-org:device:InternetGatewayDevice:1</deviceType><serviceList><service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><controlURL>/ctl</controlURL></service></serviceList></device></root>'
class H(http.server.BaseHTTPRequestHandler):
    protocol_version='HTTP/1.1'
    def log_message(self,*a): pass
    def do_GET(self):
        body = TV if 'tv' in self.path else IGD
        self.send_response(200); self.send_header('Content-Type','text/xml'); self.send_header('Transfer-Encoding','chunked'); self.send_header('Connection','close'); self.end_headers()
        for i in range(0,len(body),37): c=body[i:i+37]; self.wfile.write(b'%x\r\n'%len(c)+c+b'\r\n')
        self.wfile.write(b'0\r\n\r\n')
    def do_POST(self):
        n=int(self.headers['Content-Length']); body=self.rfile.read(n).decode(); act=self.headers['SOAPAction']; print('SOAP',act,flush=True)
        out=b'<NewExternalIPAddress>198.51.100.4</NewExternalIPAddress>' if 'GetExternal' in act else b''
        self.send_response(200); self.send_header('Content-Length',str(len(out))); self.send_header('Connection','close'); self.end_headers(); self.wfile.write(out)
def natpmp():
    s=socket.socket(socket.AF_INET,socket.SOCK_DGRAM); s.bind(('127.0.0.1',5351))
    while True:
        d,a=s.recvfrom(64)
        if mode!='natpmp': continue
        if d[1]==0: s.sendto(bytes([0,128,0,0])+struct.pack('>I',1)+bytes([192,0,2,9]),a)
        elif d[1]==1:
            print('NATPMP map', struct.unpack('>HHI',d[4:12]),flush=True)
            s.sendto(bytes([0,129,0,0])+struct.pack('>I',1)+d[4:6]+d[6:8]+d[8:12],a)
def stun():
    s=socket.socket(socket.AF_INET,socket.SOCK_DGRAM); s.bind(('127.0.0.1',13478))
    while True:
        d,a=s.recvfrom(512)
        ip=struct.unpack('>I',bytes([203,0,113,50]))[0]^0x2112A442
        attr=struct.pack('>HHBBHI',0x20,8,0,1,a[1]^0x2112,ip)
        s.sendto(struct.pack('>HHI',0x0101,len(attr),0x2112A442)+d[8:20]+attr,a)
for f in (ssdp,natpmp,stun): threading.Thread(target=f,daemon=True).start()
http.server.HTTPServer(('127.0.0.1',18080),H).serve_forever()
