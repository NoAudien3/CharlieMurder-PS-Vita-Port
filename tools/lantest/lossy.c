/* CM-VITA: tiny UDP transport for local-network (same Wi-Fi) multiplayer.
 * Used by the offline Steamworks stand-in (FNA.Steamworks.Offline/LanNet.cs) via P/Invoke "cmlan".
 * Builds for the PS Vita (SceNet) and, for testing, for Linux (POSIX sockets).
 * All addresses/ports cross the API in host byte order. Non-blocking; no threads. */
#include <stdint.h>
#include <string.h>
#include <stdio.h>
#include <stdlib.h>

#ifdef __vita__
#include <psp2/net/net.h>
#include <psp2/net/netctl.h>
#include <psp2/sysmodule.h>
#include <psp2/apputil.h>
#include <psp2/system_param.h>

static int cm_sock = -1;
static int cm_net_inited;
static void *cm_net_mem;
static uint32_t cm_ip, cm_mask;

static void cm_lan_query_addr(void)
{
	SceNetCtlInfo info;
	cm_ip = 0; cm_mask = 0;
	if (sceNetCtlInetGetInfo(SCE_NETCTL_INFO_GET_IP_ADDRESS, &info) >= 0) {
		SceNetInAddr a;
		if (sceNetInetPton(SCE_NET_AF_INET, info.ip_address, &a) > 0) cm_ip = sceNetNtohl(a.s_addr);
	}
	if (sceNetCtlInetGetInfo(SCE_NETCTL_INFO_GET_NETMASK, &info) >= 0) {
		SceNetInAddr a;
		if (sceNetInetPton(SCE_NET_AF_INET, info.netmask, &a) > 0) cm_mask = sceNetNtohl(a.s_addr);
	}
}

int cm_lan_open(int port)
{
	if (cm_sock >= 0) return 0;
	if (!cm_net_inited) {
		sceSysmoduleLoadModule(SCE_SYSMODULE_NET);
		int r = sceNetShowNetstat();
		if (r == (int) SCE_NET_ERROR_ENOTINIT) {
			SceNetInitParam p;
			cm_net_mem = malloc(256 * 1024);
			if (!cm_net_mem) return -1;
			p.memory = cm_net_mem; p.size = 256 * 1024; p.flags = 0;
			r = sceNetInit(&p);
			if (r < 0) { free(cm_net_mem); cm_net_mem = NULL; return -2; }
		}
		sceNetCtlInit(); /* already-initialized is fine */
		cm_net_inited = 1;
	}
	cm_lan_query_addr();
	int s = sceNetSocket("cmlan", SCE_NET_AF_INET, SCE_NET_SOCK_DGRAM, SCE_NET_IPPROTO_UDP);
	if (s < 0) return -3;
	int one = 1;
	sceNetSetsockopt(s, SCE_NET_SOL_SOCKET, SCE_NET_SO_BROADCAST, &one, sizeof(one));
	sceNetSetsockopt(s, SCE_NET_SOL_SOCKET, SCE_NET_SO_REUSEADDR, &one, sizeof(one));
	sceNetSetsockopt(s, SCE_NET_SOL_SOCKET, SCE_NET_SO_NBIO, &one, sizeof(one));
	SceNetSockaddrIn a;
	memset(&a, 0, sizeof(a));
	a.sin_len = sizeof(a);
	a.sin_family = SCE_NET_AF_INET;
	a.sin_port = sceNetHtons((uint16_t) port);
	a.sin_addr.s_addr = 0; /* INADDR_ANY */
	if (sceNetBind(s, (SceNetSockaddr *) &a, sizeof(a)) < 0) { sceNetSocketClose(s); return -4; }
	cm_sock = s;
	return 0;
}

void cm_lan_close(void)
{
	if (cm_sock >= 0) { sceNetSocketClose(cm_sock); cm_sock = -1; }
}

int cm_lan_send(uint32_t ip, int port, const void *buf, int len)
{
	if (cm_sock < 0) return -1;
	SceNetSockaddrIn a;
	memset(&a, 0, sizeof(a));
	a.sin_len = sizeof(a);
	a.sin_family = SCE_NET_AF_INET;
	a.sin_port = sceNetHtons((uint16_t) port);
	a.sin_addr.s_addr = sceNetHtonl(ip);
	int r = sceNetSendto(cm_sock, buf, len, 0, (SceNetSockaddr *) &a, sizeof(a));
	return r < 0 ? -2 : r;
}

int cm_lan_recv(void *buf, int cap, uint32_t *ip, int *port)
{
	if (cm_sock < 0) return -1;
	SceNetSockaddrIn a;
	unsigned int al = sizeof(a);
	int r = sceNetRecvfrom(cm_sock, buf, cap, 0, (SceNetSockaddr *) &a, &al);
	if (r < 0) return 0; /* EAGAIN (nothing waiting) or a transient error */
	*ip = sceNetNtohl(a.sin_addr.s_addr);
	*port = sceNetNtohs(a.sin_port);
	return r;
}

uint32_t cm_lan_local_ip(void) { if (!cm_ip) cm_lan_query_addr(); return cm_ip; }
uint32_t cm_lan_broadcast(void)
{
	if (!cm_ip) cm_lan_query_addr();
	if (cm_ip && cm_mask) return (cm_ip & cm_mask) | ~cm_mask;
	return 0xFFFFFFFFu;
}

int cm_lan_username(char *buf, int cap)
{
	if (cap <= 0) return 0;
	buf[0] = 0;
	SceAppUtilInitParam ip; SceAppUtilBootParam bp;
	memset(&ip, 0, sizeof(ip)); memset(&bp, 0, sizeof(bp));
	sceAppUtilInit(&ip, &bp); /* "already initialized" is fine */
	if (sceAppUtilSystemParamGetString(SCE_SYSTEM_PARAM_ID_USERNAME, (SceChar8 *) buf, cap) < 0) buf[0] = 0;
	buf[cap - 1] = 0;
	return (int) strlen(buf);
}

#else /* POSIX test build */
#include <unistd.h>
#include <fcntl.h>
#include <sys/socket.h>
#include <netinet/in.h>
#include <arpa/inet.h>

static int cm_sock = -1;
static int cm_myport;

int cm_lan_open(int port)
{
	if (cm_sock >= 0) return 0;
	int s = socket(AF_INET, SOCK_DGRAM, 0);
	if (s < 0) return -3;
	int one = 1;
	setsockopt(s, SOL_SOCKET, SO_BROADCAST, &one, sizeof(one));
	fcntl(s, F_SETFL, fcntl(s, F_GETFL) | O_NONBLOCK);
	struct sockaddr_in a;
	memset(&a, 0, sizeof(a));
	a.sin_family = AF_INET; a.sin_port = htons((uint16_t) port); a.sin_addr.s_addr = htonl(INADDR_ANY);
	if (bind(s, (struct sockaddr *) &a, sizeof(a)) < 0) { close(s); return -4; }
	cm_sock = s; cm_myport = port;
	return 0;
}
void cm_lan_close(void) { if (cm_sock >= 0) { close(cm_sock); cm_sock = -1; } }

int cm_lan_send(uint32_t ip, int port, const void *buf, int len)
{
	if (cm_sock < 0) return -1;
	static int drop = -1; if (drop < 0) { const char *d = getenv("CM_LAN_DROP"); drop = d ? atoi(d) : 0; }
	if (drop && rand() % 100 < drop) return len;
	/* CM_LAN_BLOCK=lo-hi: ports in this range can't reach each other (joiners behind separate NATs) */
	const char *bl = getenv("CM_LAN_BLOCK");
	if (bl) { int lo = atoi(bl), hi = atoi(strchr(bl, '-') + 1); if (cm_myport >= lo && cm_myport <= hi && port >= lo && port <= hi) return len; }
	struct sockaddr_in a;
	memset(&a, 0, sizeof(a));
	a.sin_family = AF_INET; a.sin_port = htons((uint16_t) port); a.sin_addr.s_addr = htonl(ip);
	int r = (int) sendto(cm_sock, buf, len, 0, (struct sockaddr *) &a, sizeof(a));
	return r < 0 ? -2 : r;
}
int cm_lan_recv(void *buf, int cap, uint32_t *ip, int *port)
{
	if (cm_sock < 0) return -1;
	struct sockaddr_in a; socklen_t al = sizeof(a);
	int r = (int) recvfrom(cm_sock, buf, cap, 0, (struct sockaddr *) &a, &al);
	if (r < 0) return 0;
	*ip = ntohl(a.sin_addr.s_addr); *port = ntohs(a.sin_port);
	return r;
}
uint32_t cm_lan_local_ip(void) { return 0x7F000001u; }
uint32_t cm_lan_broadcast(void) { return 0xFFFFFFFFu; }
int cm_lan_username(char *buf, int cap)
{
	const char *u = getenv("CM_LAN_NAME");
	snprintf(buf, cap, "%s", u ? u : "");
	return (int) strlen(buf);
}
#endif


/* ===================== Internet play helpers =====================
 * UPnP IGD: ask the home router to forward the game's UDP port to this Vita and report the
 * router's internet address. Blocking (a few seconds at most); call from a background thread.
 * Small portable socket layer below, then plain-C SSDP / HTTP / SOAP. */
#ifdef __vita__
typedef int cm_sock_t;
static int cm_u_udp(int timeout_ms)
{
	int s = sceNetSocket("cmupnp", SCE_NET_AF_INET, SCE_NET_SOCK_DGRAM, SCE_NET_IPPROTO_UDP);
	if (s < 0) return -1;
	int us = timeout_ms * 1000;
	sceNetSetsockopt(s, SCE_NET_SOL_SOCKET, SCE_NET_SO_RCVTIMEO, &us, sizeof(us));
	return s;
}
static int cm_u_tcp(uint32_t ip, int port, int timeout_ms)
{
	int s = sceNetSocket("cmupnp", SCE_NET_AF_INET, SCE_NET_SOCK_STREAM, 0);
	if (s < 0) return -1;
	int us = timeout_ms * 1000;
	sceNetSetsockopt(s, SCE_NET_SOL_SOCKET, SCE_NET_SO_RCVTIMEO, &us, sizeof(us));
	sceNetSetsockopt(s, SCE_NET_SOL_SOCKET, SCE_NET_SO_SNDTIMEO, &us, sizeof(us));
	SceNetSockaddrIn a; memset(&a, 0, sizeof(a));
	a.sin_len = sizeof(a); a.sin_family = SCE_NET_AF_INET; a.sin_port = sceNetHtons((uint16_t) port); a.sin_addr.s_addr = sceNetHtonl(ip);
	if (sceNetConnect(s, (SceNetSockaddr *) &a, sizeof(a)) < 0) { sceNetSocketClose(s); return -1; }
	return s;
}
static int cm_u_sendto(int s, uint32_t ip, int port, const void *b, int n)
{
	SceNetSockaddrIn a; memset(&a, 0, sizeof(a));
	a.sin_len = sizeof(a); a.sin_family = SCE_NET_AF_INET; a.sin_port = sceNetHtons((uint16_t) port); a.sin_addr.s_addr = sceNetHtonl(ip);
	return sceNetSendto(s, b, n, 0, (SceNetSockaddr *) &a, sizeof(a));
}
static int cm_u_recvfrom(int s, void *b, int n, uint32_t *ip)
{
	SceNetSockaddrIn a; unsigned int al = sizeof(a);
	int r = sceNetRecvfrom(s, b, n, 0, (SceNetSockaddr *) &a, &al);
	if (r >= 0 && ip) *ip = sceNetNtohl(a.sin_addr.s_addr);
	return r;
}
static int cm_u_send(int s, const void *b, int n) { return sceNetSend(s, b, n, 0); }
static int cm_u_recv(int s, void *b, int n) { return sceNetRecv(s, b, n, 0); }
static void cm_u_close(int s) { sceNetSocketClose(s); }
#else
#include <sys/time.h>
static int cm_u_udp(int timeout_ms)
{
	int s = socket(AF_INET, SOCK_DGRAM, 0);
	struct timeval tv = { timeout_ms / 1000, (timeout_ms % 1000) * 1000 };
	setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, &tv, sizeof(tv));
	return s;
}
static int cm_u_tcp(uint32_t ip, int port, int timeout_ms)
{
	int s = socket(AF_INET, SOCK_STREAM, 0);
	if (s < 0) return -1;
	struct timeval tv = { timeout_ms / 1000, (timeout_ms % 1000) * 1000 };
	setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, &tv, sizeof(tv));
	setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, &tv, sizeof(tv));
	struct sockaddr_in a; memset(&a, 0, sizeof(a));
	a.sin_family = AF_INET; a.sin_port = htons((uint16_t) port); a.sin_addr.s_addr = htonl(ip);
	if (connect(s, (struct sockaddr *) &a, sizeof(a)) < 0) { close(s); return -1; }
	return s;
}
static int cm_u_sendto(int s, uint32_t ip, int port, const void *b, int n)
{
	struct sockaddr_in a; memset(&a, 0, sizeof(a));
	a.sin_family = AF_INET; a.sin_port = htons((uint16_t) port); a.sin_addr.s_addr = htonl(ip);
	return (int) sendto(s, b, n, 0, (struct sockaddr *) &a, sizeof(a));
}
static int cm_u_recvfrom(int s, void *b, int n, uint32_t *ip)
{
	struct sockaddr_in a; socklen_t al = sizeof(a);
	int r = (int) recvfrom(s, b, n, 0, (struct sockaddr *) &a, &al);
	if (r >= 0 && ip) *ip = ntohl(a.sin_addr.s_addr);
	return r;
}
static int cm_u_send(int s, const void *b, int n) { return (int) send(s, b, n, 0); }
static int cm_u_recv(int s, void *b, int n) { return (int) recv(s, b, n, 0); }
static void cm_u_close(int s) { close(s); }
#endif

static int cm_ieq(char a, char b) { if (a >= 'A' && a <= 'Z') a += 32; if (b >= 'A' && b <= 'Z') b += 32; return a == b; }
static const char *cm_istr(const char *h, const char *n)
{
	for (; *h; h++) { const char *a = h, *b = n; while (*a && *b && cm_ieq(*a, *b)) { a++; b++; } if (!*b) return h; }
	return NULL;
}
static int cm_parse_ip(const char *s, uint32_t *ip)
{
	unsigned v[4]; int n = 0; const char *p = s;
	for (n = 0; n < 4; n++) {
		if (*p < '0' || *p > '9') return 0;
		v[n] = 0; while (*p >= '0' && *p <= '9') v[n] = v[n] * 10 + (unsigned) (*p++ - '0');
		if (v[n] > 255) return 0;
		if (n < 3) { if (*p != '.') return 0; p++; }
	}
	*ip = (v[0] << 24) | (v[1] << 16) | (v[2] << 8) | v[3];
	return (int) (p - s);
}
/* "http://a.b.c.d[:port]/path" -> ip, port, path */
static int cm_parse_url(const char *u, uint32_t *ip, int *port, char *path, int cap)
{
	if (strncmp(u, "http://", 7)) return 0;
	u += 7;
	int n = cm_parse_ip(u, ip); if (!n) return 0;
	u += n; *port = 80;
	if (*u == ':') { u++; *port = atoi(u); while (*u >= '0' && *u <= '9') u++; }
	int i = 0;
	if (*u != '/') path[i++] = '/';
	while (*u && *u != '\r' && *u != '\n' && *u != ' ' && *u != '<' && i < cap - 1) path[i++] = *u++;
	path[i] = 0;
	return 1;
}

static uint32_t cm_igd_ip; static int cm_igd_port;
static char cm_igd_ctl[256], cm_igd_svc[96];

/* One HTTP exchange; returns body length or -1. resp holds headers+body. */
static int cm_http(uint32_t ip, int port, const char *req, int reqlen, char *resp, int cap)
{
	int s = cm_u_tcp(ip, port, 3000);
	if (s < 0) return -1;
	int off = 0;
	while (off < reqlen) { int w = cm_u_send(s, req + off, reqlen - off); if (w <= 0) { cm_u_close(s); return -1; } off += w; }
	int got = 0, r;
	while (got < cap - 1 && (r = cm_u_recv(s, resp + got, cap - 1 - got)) > 0) got += r;
	cm_u_close(s);
	resp[got] = 0;
	return got > 0 ? got : -1;
}

static int cm_igd_discover(void)
{
	if (cm_igd_ctl[0]) return 0;
	uint32_t target = 0xEFFFFFFAu; int tport = 1900; /* 239.255.255.250:1900 */
	const char *ov = getenv("CM_UPNP_SSDP"); /* testing: a.b.c.d:port */
	if (ov && cm_parse_ip(ov, &target)) { const char *c = strchr(ov, ':'); if (c) tport = atoi(c + 1); }
	static char buf[65536];
	char loc[256] = { 0 };
	int s = cm_u_udp(700);
	if (s < 0) return -1;
	const char *sts[] = { "urn:schemas-upnp-org:device:InternetGatewayDevice:1", "urn:schemas-upnp-org:device:InternetGatewayDevice:2", "upnp:rootdevice" };
	for (int round = 0; round < 3 && !loc[0]; round++) {
		char q[256];
		int qn = snprintf(q, sizeof(q), "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: %s\r\n\r\n", sts[round]);
		cm_u_sendto(s, target, tport, q, qn);
		for (int k = 0; k < 8 && !loc[0]; k++) {
			int r = cm_u_recvfrom(s, buf, sizeof(buf) - 1, NULL);
			if (r <= 0) break;
			buf[r] = 0;
			const char *l = cm_istr(buf, "\nLOCATION:");
			if (!l) continue;
			l += 10; while (*l == ' ') l++;
			int i = 0; while (*l && *l != '\r' && *l != '\n' && i < (int) sizeof(loc) - 1) loc[i++] = *l++;
			loc[i] = 0;
		}
	}
	cm_u_close(s);
	if (!loc[0]) return -1;
	uint32_t ip; int port; char path[256];
	if (!cm_parse_url(loc, &ip, &port, path, sizeof(path))) return -2;
	char req[512];
	int n = snprintf(req, sizeof(req), "GET %s HTTP/1.1\r\nHost: %u.%u.%u.%u:%d\r\nConnection: close\r\n\r\n", path, ip >> 24, (ip >> 16) & 255, (ip >> 8) & 255, ip & 255, port);
	if (cm_http(ip, port, req, n, buf, sizeof(buf)) < 0) return -2;
	const char *kinds[] = { "urn:schemas-upnp-org:service:WANIPConnection:", "urn:schemas-upnp-org:service:WANPPPConnection:" };
	for (int k = 0; k < 2; k++) {
		const char *t = buf;
		while ((t = strstr(t, kinds[k])) != NULL) {
			int i = 0; const char *e = t;
			while (*e && *e != '<' && i < (int) sizeof(cm_igd_svc) - 1) cm_igd_svc[i++] = *e++;
			cm_igd_svc[i] = 0;
			const char *end = strstr(t, "</service>");
			const char *c = strstr(t, "<controlURL>");
			if (c && (!end || c < end)) {
				c += 12; while (*c == ' ' || *c == '\n' || *c == '\r' || *c == '\t') c++;
				char cu[256]; i = 0;
				while (*c && *c != '<' && i < (int) sizeof(cu) - 1) cu[i++] = *c++;
				cu[i] = 0;
				while (i > 0 && (cu[i - 1] == ' ' || cu[i - 1] == '\n' || cu[i - 1] == '\r' || cu[i - 1] == '\t')) cu[--i] = 0;
				uint32_t cip = ip; int cport = port;
				if (!strncmp(cu, "http://", 7)) { if (!cm_parse_url(cu, &cip, &cport, cm_igd_ctl, sizeof(cm_igd_ctl))) { t++; continue; } }
				else snprintf(cm_igd_ctl, sizeof(cm_igd_ctl), "%s%s", cu[0] == '/' ? "" : "/", cu);
				cm_igd_ip = cip; cm_igd_port = cport;
				return 0;
			}
			t++;
		}
	}
	return -3;
}

static int cm_soap(const char *action, const char *args, char *resp, int cap)
{
	static char body[2048], req[3072];
	int bn = snprintf(body, sizeof(body),
		"<?xml version=\"1.0\"?>\r\n<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">"
		"<s:Body><u:%s xmlns:u=\"%s\">%s</u:%s></s:Body></s:Envelope>\r\n", action, cm_igd_svc, args, action);
	int n = snprintf(req, sizeof(req),
		"POST %s HTTP/1.1\r\nHost: %u.%u.%u.%u:%d\r\nContent-Type: text/xml; charset=\"utf-8\"\r\nSOAPAction: \"%s#%s\"\r\nContent-Length: %d\r\nConnection: close\r\n\r\n%s",
		cm_igd_ctl, cm_igd_ip >> 24, (cm_igd_ip >> 16) & 255, (cm_igd_ip >> 8) & 255, cm_igd_ip & 255, cm_igd_port, cm_igd_svc, action, bn, body);
	if (cm_http(cm_igd_ip, cm_igd_port, req, n, resp, cap) < 0) return -1;
	return (strncmp(resp, "HTTP/1.", 7) == 0 && strncmp(resp + 9, "200", 3) == 0) ? 0 : -2;
}

/* Returns: 0 port opened; 1 router found but it refused the port (ext IP may still be filled);
 * -1 no UPnP router answered; -2 router description unreadable; -3 router has no WAN service. */
int cm_upnp_map(int port, char *extip, int cap)
{
	if (cap > 0) extip[0] = 0;
	int r = cm_igd_discover();
	if (r < 0) return r;
	static char resp[8192];
	if (cm_soap("GetExternalIPAddress", "", resp, sizeof(resp)) == 0) {
		const char *t = strstr(resp, "<NewExternalIPAddress>");
		if (t) { t += 22; int i = 0; while (*t && *t != '<' && i < cap - 1) extip[i++] = *t++; extip[i] = 0; }
	}
	uint32_t me = cm_lan_local_ip();
	char args[1024];
	for (int lease = 0; lease < 2; lease++) {
		snprintf(args, sizeof(args),
			"<NewRemoteHost></NewRemoteHost><NewExternalPort>%d</NewExternalPort><NewProtocol>UDP</NewProtocol>"
			"<NewInternalPort>%d</NewInternalPort><NewInternalClient>%u.%u.%u.%u</NewInternalClient><NewEnabled>1</NewEnabled>"
			"<NewPortMappingDescription>Charlie Murder Vita</NewPortMappingDescription><NewLeaseDuration>%d</NewLeaseDuration>",
			port, port, me >> 24, (me >> 16) & 255, (me >> 8) & 255, me & 255, lease == 0 ? 14400 : 0);
		if (cm_soap("AddPortMapping", args, resp, sizeof(resp)) == 0) return 0;
	}
	return 1;
}

void cm_upnp_unmap(int port)
{
	if (!cm_igd_ctl[0]) return;
	static char resp[4096]; char args[256];
	snprintf(args, sizeof(args), "<NewRemoteHost></NewRemoteHost><NewExternalPort>%d</NewExternalPort><NewProtocol>UDP</NewProtocol>", port);
	cm_soap("DeletePortMapping", args, resp, sizeof(resp));
}

/* Show a short system notification (the Vita's pop-up in the corner). */
#ifdef __vita__
#include <psp2/notificationutil.h>
int cm_lan_notify(const char *utf8)
{
	static int loaded;
	if (!loaded) { loaded = 1; sceSysmoduleLoadModule(SCE_SYSMODULE_NOTIFICATION_UTIL); }
	SceWChar16 w[64]; int i = 0;
	/* ASCII text only (addresses, port numbers) */
	while (utf8[i] && i < 63) { w[i] = (unsigned char) utf8[i] < 128 ? (SceWChar16) utf8[i] : '?'; i++; }
	w[i] = 0;
	return sceNotificationUtilSendNotification(w);
}
#else
int cm_lan_notify(const char *utf8) { fprintf(stderr, "[notify] %s\n", utf8); return 0; }
#endif
