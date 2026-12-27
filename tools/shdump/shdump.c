/* shdump: find D3D9 pixel-shader bytecode in an effect XNB and print MojoShader's GLSL ES output. */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "mojoshader.h"
int main(int c, char **v) {
  FILE *f = fopen(v[1], "rb"); fseek(f, 0, SEEK_END); long n = ftell(f); rewind(f);
  unsigned char *b = malloc(n); fread(b, 1, n, f); fclose(f);
  for (long i = 0; i + 8 < n; i += 4) {
    unsigned t; memcpy(&t, b + i, 4);
    if (t == 0xFFFF0200 || t == 0xFFFF0300 || t == 0xFFFF0201) {
      const MOJOSHADER_parseData *pd = MOJOSHADER_parse("glsles", "main", b + i, n - i, 0, 0, 0, 0, 0, 0, 0);
      printf("==== PS at 0x%lx: %d instructions, errors %d\n", i, pd->instruction_count, pd->error_count);
      if (pd->error_count) printf("%s\n", pd->errors[0].error); else printf("%.*s\n", pd->output_len, pd->output);
      MOJOSHADER_freeParseData(pd);
    }
  }
  return 0;
}
