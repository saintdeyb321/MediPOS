# MediPOS frontend

PWA React/TypeScript con Vite, TanStack Query, React Router y Tailwind. El [estado del MVP](../docs/CURRENT_STATE.md) indica los recorridos pendientes de aceptación.

Desde `frontend/`, con Node 24 (versión local observada 24.18.1):

```powershell
npm ci
npm run build
npm run lint
npm run test -- src/app/router/EntryRouter.test.tsx src/features/platform/PlatformPage.test.tsx
```

El [arranque DEV](../backend/README.md#arrancar-dev) compila `dist/` y sirve React, la API y Google OAuth bajo [localhost:7243](https://localhost:7243/). Tras editar React, ejecuta `npm.cmd --prefix frontend run build` desde la raíz. Para iterar con el backend abierto, usa estas líneas en otra terminal PowerShell:

```powershell
Set-Location C:\Proyectos\MediPOS\frontend
npm.cmd exec -- vite build --watch
```

El modo watch recompila el bundle. Usa el build normal para verificar tipos y generar un corte completo. Con conexión, recarga para solicitar el HTML vigente. Cuando termines una operación activa, cierra las pestañas de MediPOS y abre el sitio de nuevo para que el nuevo Service Worker se active. Conserva IndexedDB, las colas y las operaciones pendientes.

`src/app` compone rutas, layouts y providers. `src/features` organiza flujos y clientes por módulo. `src/shared` contiene HTTP, componentes y utilidades comunes. La [referencia histórica del frontend](README.history.md) conserva evidencias, bloqueos anteriores y recorridos históricos.
