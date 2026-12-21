import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import {
  ApplicationConfig,
  inject,
  provideAppInitializer,
  provideBrowserGlobalErrorListeners,
} from '@angular/core';
import {
  provideClientHydration,
  withEventReplay,
  withNoHttpTransferCache,
} from '@angular/platform-browser';
import {
  provideRouter,
  TitleStrategy,
  withComponentInputBinding,
  withInMemoryScrolling,
} from '@angular/router';
import { routes } from './app.routes';
import { apiBaseUrlInterceptor } from './core/api-base-url.interceptor';
import { authInterceptor } from './core/auth.interceptor';
import { errorInterceptor } from './core/error.interceptor';
import { loadingInterceptor } from './core/loading.interceptor';
import { SeoService, SeoTitleStrategy } from './core/seo/seo.service';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(
      routes,
      withComponentInputBinding(),
      // A new page starts at the top and Back returns to the saved position. Filter, sort and "טען עוד"
      // navigations opt out with scroll: 'manual' (CatalogListState), so the page stays where it is (D49).
      withInMemoryScrolling({ scrollPositionRestoration: 'enabled', anchorScrolling: 'enabled' }),
    ),
    // Created before the first navigation, so every page starts from its own search-engine defaults (T-50).
    provideAppInitializer(() => {
      inject(SeoService);
    }),
    { provide: TitleStrategy, useExisting: SeoTitleStrategy },
    // Data for hydration goes through transferCached (core/transfer-cached.ts), not the automatic HTTP cache.
    provideClientHydration(withEventReplay(), withNoHttpTransferCache()),
    // Order matters: the first interceptor is the outermost. errorInterceptor sees every failure (including the
    // SSR timeout) and turns it into an ApiError; apiBaseUrlInterceptor runs last, right before the request leaves.
    provideHttpClient(
      withFetch(),
      withInterceptors([
        errorInterceptor,
        authInterceptor,
        loadingInterceptor,
        apiBaseUrlInterceptor,
      ]),
    ),
  ],
};
