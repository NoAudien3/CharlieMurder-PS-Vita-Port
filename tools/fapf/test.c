/* Plays N streamed waves from track.xwb at once with an artificially slow file (like the Vita memory
 * card) and times FAudio's mixing passes. A pass much longer than the device period = audible dropout. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>
#include <unistd.h>
#include "FACT_internal.h"
static FAudioIOStream *inner; static int delay_ms;
static size_t slow_read(void *d, void *dst, size_t sz, size_t n) { usleep(delay_ms * 1000); return inner->read(inner->data, dst, sz, n); }
static int64_t slow_seek(void *d, int64_t off, int w) { return inner->seek(inner->data, off, w); }
static int slow_close(void *d) { return inner->close(inner->data); }
static double now_ms(void) { struct timespec t; clock_gettime(CLOCK_MONOTONIC, &t); return t.tv_sec * 1e3 + t.tv_nsec / 1e6; }
static double t0, worst, total; static int passes, over;
static void FAUDIOCALL pstart(FAudioEngineCallback *c) { t0 = now_ms(); }
static void FAUDIOCALL pend(FAudioEngineCallback *c) { double d = now_ms() - t0; if (d > worst) worst = d; if (d > 10) over++; total += d; passes++; }
static void FAUDIOCALL perr(FAudioEngineCallback *c, uint32_t e) {}
int main(int argc, char **argv)
{
	const char *dir = argv[1]; int nwaves = atoi(argv[2]); delay_ms = atoi(argv[3]); int secs = atoi(argv[4]);
	char p[512];
	snprintf(p, sizeof p, "%s/sfxproj4.xgs", dir);
	FILE *f = fopen(p, "rb"); static char xgs[4096]; size_t xn = fread(xgs, 1, sizeof xgs, f); fclose(f);
	FACTAudioEngine *eng; FACTCreateEngine(0, &eng);
	FACTRuntimeParameters rp; memset(&rp, 0, sizeof rp);
	rp.pGlobalSettingsBuffer = xgs; rp.globalSettingsBufferSize = (uint32_t) xn;
	if (FACTAudioEngine_Initialize(eng, &rp)) { printf("init failed\n"); return 1; }
	FAudioEngineCallback cb = { perr, pend, pstart };
	FAudio_RegisterForCallbacks(eng->audio, &cb);
	snprintf(p, sizeof p, "%s/track.xwb", dir);
	inner = FAudio_fopen(p);
	FAudioIOStream slow = { NULL, slow_read, slow_seek, slow_close, inner->lock };
	FACTStreamingParameters sp; memset(&sp, 0, sizeof sp); sp.file = &slow;
	FACTWaveBank *wb; if (FACTAudioEngine_CreateStreamingWaveBank(eng, &sp, &wb)) { printf("bank failed\n"); return 1; }
	for (int i = 0; i < 20; i++) { FACTAudioEngine_DoWork(eng); usleep(20000); }
	FACTWave *w[8];
	double ps = now_ms();
	for (int i = 0; i < nwaves; i++) FACTWaveBank_Play(wb, (uint16_t) i, 0, 0, 0, &w[i]);
	printf("prepare+start of %d waves took %.0f ms (game thread)\n", nwaves, now_ms() - ps);
	worst = 0; total = 0; passes = 0; over = 0;
	for (int t = 0; t < secs * 50; t++) { FACTAudioEngine_DoWork(eng); usleep(20000); }
	printf("waves %d, read delay %d ms: %d mix passes, average %.2f ms, worst %.1f ms, %d over 10 ms\n", nwaves, delay_ms, passes, total / passes, worst, over);
	for (int i = 0; i < nwaves; i++) FACTWave_Destroy(w[i]);
	FACTWaveBank_Destroy(wb);
	FACTAudioEngine_ShutDown(eng);
	return 0;
}
