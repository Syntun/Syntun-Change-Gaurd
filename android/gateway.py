"""Authenticated HTTPS access to the existing shared SQL catalog."""
import hmac
import json
import os
import ssl
import uuid
from http.server import BaseHTTPRequestHandler,ThreadingHTTPServer
import pyodbc

TOKEN=os.environ['SYNTUN_TOKEN'].encode()
if len(TOKEN)<32: raise ValueError('Use at least 32 random token characters')

def validate(c):
    def text(v,n,empty=False):
        if not isinstance(v,str) or len(v)>n or (not empty and not v.strip()): raise ValueError('text')
    if c['version']!=1 or not .5<=c['threshold']<=.99 or not isinstance(c['topics'],list) or len(c['topics'])>500: raise ValueError('catalog')
    ids=set()
    for t in c['topics']:
        text(t['id'],200);text(t['name'],120)
        if t['id'] in ids or not isinstance(t['enabled'],bool):raise ValueError('topic')
        ids.add(t['id'])
        for key,limit in [('aliases',200),('examples',1000)]:
            if not isinstance(t[key],list) or len(t[key])>100:raise ValueError(key)
            for s in t[key]:text(s,limit)
        if not isinstance(t['warnings'],list) or len(t['warnings'])>200:raise ValueError('warnings')
        for w in t['warnings']:
            text(w['text'],2000);text(w['area'],200,True)
            if w['severity'] not in ('کم','متوسط','زیاد'):raise ValueError('severity')

class Handler(BaseHTTPRequestHandler):
    def reply(self,status,data=None):
        body=json.dumps(data,ensure_ascii=False).encode() if data is not None else b''
        self.send_response(status)
        for k,v in {'Content-Type':'application/json; charset=utf-8','Content-Length':str(len(body)),'Cache-Control':'no-store','Access-Control-Allow-Origin':'https://appassets.androidplatform.net','Access-Control-Allow-Headers':'Authorization, Content-Type','Access-Control-Allow-Methods':'GET, PUT, OPTIONS','Access-Control-Allow-Private-Network':'true'}.items():self.send_header(k,v)
        self.end_headers();self.wfile.write(body)
    def do_OPTIONS(self):self.reply(204)
    def catalog(self,write):
        if self.path!='/catalog':return self.reply(404)
        if not hmac.compare_digest(self.headers.get('Authorization','').encode(),b'Bearer '+TOKEN):return self.reply(401)
        try:
            if write:
                size=int(self.headers.get('Content-Length',0))
                if not 0<size<=10*1024*1024:return self.reply(413)
                obj=json.loads(self.rfile.read(size));stamp=str(uuid.UUID(obj['stamp']));c=obj['catalog'];validate(c)
            with pyodbc.connect(os.environ['SYNTUN_SQL'],timeout=10,autocommit=True) as db:
                if write:
                    row=db.execute('EXEC dbo.ChangeGuardSave ?, ?',stamp,json.dumps(c,ensure_ascii=False)).fetchone()
                    return self.reply(200,{'stamp':str(row[0])})
                row=db.execute('EXEC dbo.ChangeGuardRead').fetchone()
                self.reply(200,{'stamp':str(row[0]),'catalog':json.loads(row[1]) if row[1] else None})
        except (ValueError,TypeError,KeyError):self.reply(400)
        except pyodbc.Error as e:self.reply(409 if '51001' in str(e) else 503)
    def do_GET(self):self.catalog(False)
    def do_PUT(self):self.catalog(True)

if __name__=='__main__':
    httpd=ThreadingHTTPServer((os.environ['SYNTUN_BIND'],8443),Handler)
    tls=ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER);tls.load_cert_chain(os.environ['SYNTUN_CERT'],os.environ['SYNTUN_KEY'])
    httpd.socket=tls.wrap_socket(httpd.socket,server_side=True);httpd.serve_forever()
