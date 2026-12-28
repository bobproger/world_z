import './ui/style.css';
import { App, fatal } from './core/App';

const $ = (id: string): HTMLElement => document.getElementById(id)!;
const app = new App($('view'), $('touch'), $('ui'));
(window as unknown as { __app: App }).__app = app;
addEventListener('unhandledrejection', (e) => app.errors.push(String(e.reason)));
addEventListener('error', (e) => app.errors.push(e.message));
app.start().catch((e: unknown) => { console.error(e); app.errors.push(String(e)); fatal($('ui'), e); });
