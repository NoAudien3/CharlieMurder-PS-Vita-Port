#include <stdio.h>
int cm_upnp_map(int,char*,int); int cm_upnp_diag(char*,int); void cm_upnp_unmap(int);
int main(){ char e[64], d[1600]; int r=cm_upnp_map(27886,e,64); cm_upnp_diag(d,1600); printf("result %d ext '%s'\n  %s\n",r,e,d); cm_upnp_unmap(27886); return 0; }
