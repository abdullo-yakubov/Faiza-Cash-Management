import React, {useEffect, useState} from 'react';
import {createRoot} from 'react-dom/client';
import App from './app/App';
import {Login} from './pages/Login';
import '@fontsource-variable/manrope';
import './styles/app.css';
import './styles/refinements.css';
import './styles/animations.css';
import './styles/password-input.css';
import './styles/access-management.css';
import './styles/workspace.css';
import './styles/tokens.css';
import './styles/brand.css';
import './styles/design-2026.css';
import './styles/faiza-navy.css';

function recoveryToken() {
  const [path, query] = window.location.hash.split('?');
  return path === '#/reset-password' ? new URLSearchParams(query).get('token') ?? '' : null;
}

function Root() {
  const [token, setToken] = useState(recoveryToken);
  useEffect(() => {
    const update = () => setToken(recoveryToken());
    window.addEventListener('hashchange', update);
    return () => window.removeEventListener('hashchange', update);
  }, []);
  if (token !== null) return <Login key={token} resetToken={token} onExitReset={() => {
    window.history.replaceState(null, '', window.location.pathname + window.location.search);
    setToken(null);
  }}/>;
  return <App/>;
}

createRoot(document.getElementById('root')).render(<Root/>);
