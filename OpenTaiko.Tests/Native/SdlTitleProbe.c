#include <SDL.h>
#include <SDL_syswm.h>
#include <X11/Xlib.h>
#include <X11/Xatom.h>
#include <stdio.h>
#include <string.h>

int main(void) {
	if (SDL_Init(SDL_INIT_VIDEO) != 0) return 1;
	SDL_Window *window = SDL_CreateWindow("OpenTaiko title test", SDL_WINDOWPOS_UNDEFINED, SDL_WINDOWPOS_UNDEFINED, 320, 200, SDL_WINDOW_SHOWN);
	if (!window) { fprintf(stderr, "%s\n", SDL_GetError()); SDL_Quit(); return 1; }
	SDL_SysWMinfo info;
	SDL_VERSION(&info.version);
	if (!SDL_GetWindowWMInfo(window, &info) || info.subsystem != SDL_SYSWM_X11) {
		fprintf(stderr, "X11 SDL window required\n");
		SDL_DestroyWindow(window); SDL_Quit(); return 1;
	}
	const char *title = "OpenTaiko audio title test";
	SDL_SetWindowTitle(window, title);
	SDL_PumpEvents();
	XSync(info.info.x11.display, False);
	char *actual = NULL;
	int found = XFetchName(info.info.x11.display, info.info.x11.window, &actual);
	Atom property = XInternAtom(info.info.x11.display, "_NET_WM_NAME", False), type;
	int format;
	unsigned long length, remaining;
	unsigned char *modern = NULL;
	XGetWindowProperty(info.info.x11.display, info.info.x11.window, property, 0, 256, False, AnyPropertyType, &type, &format, &length, &remaining, &modern);
	printf("SDL title: %s; X11 title: %s; EWMH title: %s\n", SDL_GetWindowTitle(window), actual ? actual : "<missing>", modern ? (const char *)modern : "<missing>");
	int result = (found && actual && strcmp(title, actual) == 0) || (modern && strcmp(title, (const char *)modern) == 0) ? 0 : 1;
	if (actual) XFree(actual);
	if (modern) XFree(modern);
	if (result) {
		Atom utf8 = XInternAtom(info.info.x11.display, "UTF8_STRING", False);
		XStoreName(info.info.x11.display, info.info.x11.window, title);
		XChangeProperty(info.info.x11.display, info.info.x11.window, property, utf8, 8, PropModeReplace, (const unsigned char *)title, (int)strlen(title));
		XSync(info.info.x11.display, False);
		actual = NULL;
		found = XFetchName(info.info.x11.display, info.info.x11.window, &actual);
		printf("Direct X11 title: %s\n", actual ? actual : "<missing>");
		result = found && actual && strcmp(title, actual) == 0 ? 0 : 1;
		if (actual) XFree(actual);
	}
	SDL_DestroyWindow(window);
	SDL_Quit();
	return result;
}