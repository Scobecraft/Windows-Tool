/* Kleiner XQuartz-Test: zeichnet ein großes Fenster ganz oder in Streifen und meldet, ob XQuartz antwortet. */
#include <X11/Xlib.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <unistd.h>
int main(int argc, char **argv) {
    const char *mode = argc > 1 ? argv[1] : "full";
    int w = argc > 2 ? atoi(argv[2]) : 1320, h = argc > 3 ? atoi(argv[3]) : 860, strip = argc > 4 ? atoi(argv[4]) : 128;
    Display *d = XOpenDisplay(NULL);
    if (!d) { printf("keine Anzeige\n"); return 2; }
    int s = DefaultScreen(d);
    Window win = XCreateSimpleWindow(d, RootWindow(d, s), 60, 60, w, h, 0, 0, 0xffffff);
    XSelectInput(d, win, ExposureMask);
    XMapWindow(d, win);
    XEvent ev; do XNextEvent(d, &ev); while (ev.type != Expose);
    GC gc = XCreateGC(d, win, 0, NULL);
    Pixmap pm = XCreatePixmap(d, win, w, h, DefaultDepth(d, s));
    XSetForeground(d, gc, 0x1e6fff); XFillRectangle(d, pm, gc, 0, 0, w, h);
    XSetForeground(d, gc, 0xff8800); XFillRectangle(d, pm, gc, w / 4, h / 4, w / 2, h / 2);
    XSync(d, False);
    printf("Fenster %dx%d, Modus %s\n", w, h, mode); fflush(stdout);
    for (int round = 0; round < 3; round++) {
        if (!strcmp(mode, "full")) XCopyArea(d, pm, win, gc, 0, 0, w, h, 0, 0);
        else if (!strcmp(mode, "fill")) { XSetForeground(d, gc, 0x22aa44); XFillRectangle(d, win, gc, 0, 0, w, h); }
        else for (int y = 0; y < h; y += strip) { XCopyArea(d, pm, win, gc, 0, y, w, strip, 0, y); XSync(d, False); }
        XSync(d, False);
        printf("Runde %d fertig\n", round + 1); fflush(stdout);
        sleep(1);
    }
    printf("OK\n"); fflush(stdout);
    sleep(30);
    return 0;
}
