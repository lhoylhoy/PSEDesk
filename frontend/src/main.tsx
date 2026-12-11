import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import App from './App';
import './index.css';
import { registerDeskServiceWorker } from './lib/installApp';

const container = document.getElementById('root');

if (!container) {
  throw new Error('Root container #root is missing from index.html.');
}

createRoot(container).render(
  <StrictMode>
    <App />
  </StrictMode>,
);

// The app-shell worker is what makes the terminal installable (Chrome requires a `fetch` handler
// before it offers *Install*) and what lets an installed launch paint without the network. It is
// registered from the production bundle only: a dev-server cache would outlive every edit.
void registerDeskServiceWorker({
  production: import.meta.env.PROD,
  secureContext: window.isSecureContext,
  supported: 'serviceWorker' in navigator,
});
