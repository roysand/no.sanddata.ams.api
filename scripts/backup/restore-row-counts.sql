-- Row count of every table in public, to compare a restored copy with production (spec 023, BackupAndRestore.md).
-- Run it on both with the same cutoff, the time in the copy's name:
--   psql -U appuser -d <database> -v cutoff='2026-12-04T02:15Z' -f restore-row-counts.sql
-- Rows added after the cutoff don't count. Tables without "CreatedAt" are counted in full.
\set ON_ERROR_STOP on
\set QUIET on
\pset footer off
SET timezone = 'UTC';

SELECT t.table_name,
       CASE WHEN c.column_name IS NULL THEN 'all rows' ELSE 'to cutoff' END AS counted,
       (xpath('/row/n/text()', query_to_xml(
           format('SELECT count(*) AS n FROM public.%I', t.table_name)
               || CASE WHEN c.column_name IS NULL THEN ''
                       ELSE format(' WHERE "CreatedAt" <= %L', :'cutoff') END,
           false, true, '')))[1]::text::bigint AS row_count
FROM information_schema.tables AS t
LEFT JOIN information_schema.columns AS c
    ON c.table_schema = t.table_schema AND c.table_name = t.table_name AND c.column_name = 'CreatedAt'
WHERE t.table_schema = 'public' AND t.table_type = 'BASE TABLE'
ORDER BY t.table_name COLLATE "C";
