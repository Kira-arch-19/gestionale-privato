BEGIN;
ALTER TABLE "PersonalEntries" ADD COLUMN IF NOT EXISTS "FixedId" uuid, ADD COLUMN IF NOT EXISTS "FixedMonth" date;
CREATE UNIQUE INDEX IF NOT EXISTS "IX_PersonalEntries_OwnerId_FixedId_FixedMonth" ON "PersonalEntries" ("OwnerId","FixedId","FixedMonth");
COMMIT;
BEGIN;
ALTER TABLE "PersonalEntries" ADD COLUMN IF NOT EXISTS "ExpenseCategory" text;
CREATE UNIQUE INDEX IF NOT EXISTS "IX_PersonalEntries_BudgetMonth" ON "PersonalEntries" ("OwnerId","Date") WHERE "Module"='tetto';
COMMIT;
