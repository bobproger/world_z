import type { CapacitorConfig } from '@capacitor/cli';

const config: CapacitorConfig = {
  appId: 'ru.realitywalk.quarter',
  appName: 'Квартал после дождя',
  webDir: 'dist',
  backgroundColor: '#14161A',
  // Панели прячет MainActivity, а поля под вырез экрана берутся из env(safe-area-inset-*).
  plugins: { SystemBars: { disabled: true } },
  android: { allowMixedContent: false, webContentsDebuggingEnabled: false },
};

export default config;
