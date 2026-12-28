# MediPOS

SaaS para boticas independientes del Perú. Monolito modular .NET 10 y PostgreSQL 18, con PWA React/TypeScript.

- [Estado actual y próxima simulación](docs/CURRENT_STATE.md)
- [Arranque y validación del backend](backend/README.md) · [Frontend](frontend/README.md)
- [Requisitos](docs/SPEC.md) · [Arquitectura](docs/ARCHITECTURE.md) · [Decisiones](docs/ADR.md)
- [Instrucciones para colaboradores](AGENTS.md)

Desde la terminal PowerShell de VS Code abierta en la raíz, ejecuta `& .\backend\tools\start-dev.ps1` y abre [localhost:7243](https://localhost:7243/). El arranque usa el proyecto local y genera `frontend/dist`. El [README del backend](backend/README.md#arrancar-dev) describe el modo watch y la configuración privada.
