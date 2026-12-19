BEGIN;
ALTER TABLE "PersonalEntries" ADD COLUMN IF NOT EXISTS "FixedId" uuid, ADD COLUMN IF NOT EXISTS "FixedMonth" date;
CREATE UNIQUE INDEX IF NOT EXISTS "IX_PersonalEntries_OwnerId_FixedId_FixedMonth" ON "PersonalEntries" ("OwnerId","FixedId","FixedMonth");
COMMIT;
