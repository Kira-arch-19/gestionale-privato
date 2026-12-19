-- Additive, idempotent development upgrade for the original Codebook database.
-- Do not run EF migrations against an existing EnsureCreated database without a proper baseline.
BEGIN;
ALTER TABLE IF EXISTS "AspNetUsers"
    ADD COLUMN IF NOT EXISTS "DisplayName" character varying(120),
    ADD COLUMN IF NOT EXISTS "IsActive" boolean NOT NULL DEFAULT true,
    ADD COLUMN IF NOT EXISTS "MustChangePassword" boolean NOT NULL DEFAULT false;
ALTER TABLE IF EXISTS "BusinessEntries"
    ADD COLUMN IF NOT EXISTS "ContactName" character varying(120),
    ADD COLUMN IF NOT EXISTS "ContactEmail" character varying(254),
    ADD COLUMN IF NOT EXISTS "ContactPhone" character varying(40),
    ADD COLUMN IF NOT EXISTS "Address" character varying(250),
    ADD COLUMN IF NOT EXISTS "VatNumber" character varying(30),
    ADD COLUMN IF NOT EXISTS "TaxCode" character varying(30),
    ADD COLUMN IF NOT EXISTS "Pec" character varying(254),
    ADD COLUMN IF NOT EXISTS "Sdi" character varying(16);
ALTER TABLE IF EXISTS "BusinessEntries"
    ADD COLUMN IF NOT EXISTS "Category" text,
    ADD COLUMN IF NOT EXISTS "Priority" text,
    ADD COLUMN IF NOT EXISTS "JobId" uuid REFERENCES "BusinessEntries"("Id") ON DELETE RESTRICT,
    ADD COLUMN IF NOT EXISTS "ClientKind" text,
    ADD COLUMN IF NOT EXISTS "FirstName" text,
    ADD COLUMN IF NOT EXISTS "LastName" text,
    ADD COLUMN IF NOT EXISTS "CompanyName" text,
    ADD COLUMN IF NOT EXISTS "ClientId" uuid REFERENCES "BusinessEntries"("Id") ON DELETE RESTRICT;
DO $$
BEGIN
 IF to_regclass('"BusinessEntries"') IS NOT NULL THEN
   CREATE TABLE IF NOT EXISTS "ProjectParts" (
      "Id" uuid PRIMARY KEY,
      "ProjectId" uuid NOT NULL REFERENCES "BusinessEntries"("Id") ON DELETE RESTRICT,
      "ParentId" uuid REFERENCES "ProjectParts"("Id") ON DELETE RESTRICT,
      "Kind" text NOT NULL, "Label" text NOT NULL, "Done" boolean NOT NULL,
      "Quantity" numeric(12,2), "Data" bytea, "CreatedAt" timestamptz NOT NULL
   );
   ALTER TABLE "ProjectParts"
      ADD COLUMN IF NOT EXISTS "Priority" text,
      ADD COLUMN IF NOT EXISTS "Notes" text,
      ADD COLUMN IF NOT EXISTS "Due" date,
      ADD COLUMN IF NOT EXISTS "DueTime" time without time zone,
      ADD COLUMN IF NOT EXISTS "InProgress" boolean;
   CREATE INDEX IF NOT EXISTS "IX_ProjectParts_ProjectId" ON "ProjectParts" ("ProjectId");
   CREATE INDEX IF NOT EXISTS "IX_ProjectParts_ParentId" ON "ProjectParts" ("ParentId");
   CREATE INDEX IF NOT EXISTS "IX_BusinessEntries_JobId" ON "BusinessEntries" ("JobId");
   CREATE INDEX IF NOT EXISTS "IX_BusinessEntries_ClientId" ON "BusinessEntries" ("ClientId");
 END IF;
END $$;
ALTER TABLE IF EXISTS "BusinessEntries"
    ADD COLUMN IF NOT EXISTS "AgendaClientId" uuid REFERENCES "BusinessEntries"("Id") ON DELETE SET NULL,
    ADD COLUMN IF NOT EXISTS "AgendaProjectId" uuid REFERENCES "BusinessEntries"("Id") ON DELETE SET NULL,
    ADD COLUMN IF NOT EXISTS "Place" text,
    ADD COLUMN IF NOT EXISTS "EndTime" time without time zone;
ALTER TABLE IF EXISTS "PersonalEntries"
    ADD COLUMN IF NOT EXISTS "Place" text,
    ADD COLUMN IF NOT EXISTS "EndTime" time without time zone;
ALTER TABLE IF EXISTS "BusinessEntries"
    ADD COLUMN IF NOT EXISTS "PlanId" uuid REFERENCES "BusinessEntries"("Id") ON DELETE RESTRICT,
    ADD COLUMN IF NOT EXISTS "PaidMonth" date;
DO $$
BEGIN
 IF to_regclass('"BusinessEntries"') IS NOT NULL THEN
   CREATE UNIQUE INDEX IF NOT EXISTS "IX_BusinessEntries_PlanId_PaidMonth" ON "BusinessEntries" ("PlanId","PaidMonth");
 END IF;
END $$;
COMMIT;
