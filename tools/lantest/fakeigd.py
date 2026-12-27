# Fake UPnP router for tests: SSDP on 127.0.0.1:19000, HTTP on 127.0.0.1:18080
import socket, threading, http.server, sys
def ssdp():
    s=socket.socket(socket.AF_INET,socket.SOCK_DGRAM); s.bind(('127.0.0.1',19000))
    while True:
        d,a=s.recvfrom(2048)
        if b'M-SEARCH' in d:
            s.sendto(b'HTTP/1.1 200 OK\r\nST: upnp:rootdevice\r\nLocation: http://127.0.0.1:18080/rootDesc.xml\r\n\r\n',a)
DESC=b'''<?xml version="1.0"?><root><device><serviceList>
<service><serviceType>urn:schemas-upnp-org:service:Layer3Forwarding:1</serviceType><controlURL>/l3f</controlURL></service>
</serviceList><deviceList><device><deviceList><device><serviceList>
<service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><serviceId>x</serviceId>
<controlURL>
  /ctl/IPConn </controlURL></service></serviceList></device></deviceList></device></deviceList></device></root>'''
class H(http.server.BaseHTTPRequestHandler):
    def log_message(self,*a): pass
    def do_GET(self):
        self.send_response(200); self.send_header('Content-Type','text/xml'); self.end_headers(); self.wfile.write(DESC)
    def do_POST(self):
        n=int(self.headers['Content-Length']); body=self.rfile.read(n).decode()
        act=self.headers['SOAPAction']; print('SOAP',self.path,act, 'lease' , body.split('<NewLeaseDuration>')[1].split('<')[0] if 'Lease' in body else '', flush=True)
        if 'AddPortMapping' in act and '<NewLeaseDuration>14400' in body and REJECT_LEASE:
            self.send_response(500); self.end_headers(); self.wfile.write(b'<errorCode>725</errorCode>'); return
        out='<NewExternalIPAddress>203.0.113.7</NewExternalIPAddress>' if 'GetExternal' in act else ''
        self.send_response(200); self.send_header('Content-Type','text/xml'); self.end_headers()
        self.wfile.write(('<?xml version="1.0"?><s:Envelope><s:Body>%s</s:Body></s:Envelope>'%out).encode())
REJECT_LEASE = len(sys.argv)>1
threading.Thread(target=ssdp,daemon=True).start()
http.server.HTTPServer(('127.0.0.1',18080),H).serve_forever()
