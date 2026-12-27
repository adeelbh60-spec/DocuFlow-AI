.PHONY: up down rebuild logs migrate test test-backend test-frontend benchmark

up:
	docker compose up -d --build

down:
	docker compose down

rebuild:
	docker compose build --no-cache && docker compose up -d

logs:
	docker compose logs -f

migrate:
	dotnet tool restore && dotnet ef database update --project src/DocuFlow.Infrastructure/DocuFlow.Infrastructure.csproj --startup-project src/DocuFlow.Api/DocuFlow.Api.csproj

test-backend:
	dotnet test DocuFlow.slnx

test-frontend:
	npm --prefix src/web run test && npm --prefix src/web run build

test: test-backend test-frontend

benchmark:
	python3 experiment/generate_dataset.py && python3 experiment/evaluate.py --skip-live
