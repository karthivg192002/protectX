import { provideHttpClient, withFetch, withInterceptors } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import { provideNzI18n, en_US } from 'ng-zorro-antd/i18n';
import { provideNzIcons } from 'ng-zorro-antd/icon';
import {
  CheckCircleFill, CloseCircleFill, CloseOutline, DownOutline, ExclamationCircleFill, InfoCircleFill, LoadingOutline, SearchOutline, WarningFill,
} from '@ant-design/icons-angular/icons';
import { routes } from './app.routes';
import { authInterceptor, tenantInterceptor } from './core/interceptors';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    provideHttpClient(withFetch(), withInterceptors([tenantInterceptor, authInterceptor])),
    provideNzI18n(en_US),
    // Icons are bundled, so nothing is fetched at run time and the CSP can stay at 'self'.
    provideNzIcons([CheckCircleFill, CloseCircleFill, CloseOutline, DownOutline, ExclamationCircleFill, InfoCircleFill, LoadingOutline, SearchOutline, WarningFill]),
  ],
};
