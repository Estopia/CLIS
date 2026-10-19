.PHONY: setup web api worker simulator build test lint check infra-build

setup:
	pnpm install --frozen-lockfile
	node scripts/dotnet.mjs restore backend/CLIS.sln --locked-mode

web:
	pnpm web:dev

api:
	node scripts/dotnet.mjs run --project backend/src/Clis.Api

worker:
	node scripts/dotnet.mjs run --project backend/src/Clis.Worker

simulator:
	node scripts/dotnet.mjs run --project backend/tools/Clis.AnalyzerSimulator

build:
	pnpm build
	node scripts/dotnet.mjs build backend/CLIS.sln

test:
	pnpm web:test
	node scripts/dotnet.mjs test backend/CLIS.sln

lint:
	pnpm lint
	pnpm typecheck
	pnpm format:check

check:
	pnpm check

infra-build:
	pnpm infra:build