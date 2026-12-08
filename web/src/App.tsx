import { BrowserRouter, Navigate, NavLink, Route, Routes } from 'react-router';
import { Logo } from './components/Logo';
import { FormatsPage } from './formats';
import { GeneralPage } from './general';
import { PreviewPage } from './preview';
import { SessionGate } from './session';
import { ServersPage } from './servers';

/** Every page route; the page folders own their content. Tests mount this inside a MemoryRouter. */
export function AppRoutes() {
  return (
    <>
      <header>
        <h1>
          <Logo />
        </h1>
      </header>
      <SessionGate>
        <nav aria-label="Pages">
          <NavLink to="/preview">Preview</NavLink> <NavLink to="/servers">Servers</NavLink>{' '}
          <NavLink to="/formats">Formats</NavLink> <NavLink to="/general">General</NavLink>
        </nav>
        <main>
          <Routes>
            <Route path="/preview" element={<PreviewPage />} />
            <Route path="/servers" element={<ServersPage />} />
            <Route path="/formats" element={<FormatsPage />} />
            <Route path="/general" element={<GeneralPage />} />
            <Route path="*" element={<Navigate to="/preview" replace />} />
          </Routes>
        </main>
      </SessionGate>
    </>
  );
}

export function App() {
  return (
    <BrowserRouter>
      <AppRoutes />
    </BrowserRouter>
  );
}
