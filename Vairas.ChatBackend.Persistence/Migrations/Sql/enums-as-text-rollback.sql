-- Brings the enum types back and stores the five columns in them again. A row whose text is not a label of its
-- type stops the rollback; the service writes no such value.
--
-- The constraints and indexes that compare such a column with a label are dropped and created again for the same
-- reason as on the way up: PostgreSQL stores them with a cast to the type of the column.

CREATE TYPE conversation_status AS ENUM ('Open', 'Archived');
CREATE TYPE message_role AS ENUM ('User', 'Assistant');
CREATE TYPE run_status AS ENUM ('Queued', 'Running', 'AwaitingConfirmation', 'Completed', 'Failed', 'Cancelled');
CREATE TYPE tool_effect AS ENUM ('Read', 'Write');
CREATE TYPE invocation_status AS ENUM (
  'Prepared', 'AwaitingConfirmation', 'Confirmed', 'Executing', 'Succeeded', 'Rejected', 'Failed', 'Unknown',
  'Expired', 'Cancelled');

DROP INDEX one_active_run;
DROP INDEX one_active_preview;
DROP INDEX pending_lesson_recovery;

ALTER TABLE conversation
  DROP CONSTRAINT conversation_archive_shape,
  DROP CONSTRAINT conversation_archive_request_ck;
ALTER TABLE chat_message
  DROP CONSTRAINT message_request_role;
ALTER TABLE assistant_run
  DROP CONSTRAINT run_response_shape,
  DROP CONSTRAINT run_finished_shape;
ALTER TABLE tool_invocation
  DROP CONSTRAINT invocation_effect_shape,
  DROP CONSTRAINT invocation_effect_status,
  DROP CONSTRAINT invocation_finished_shape;

ALTER TABLE conversation ALTER COLUMN status TYPE conversation_status USING status::conversation_status;
ALTER TABLE chat_message ALTER COLUMN role TYPE message_role USING role::message_role;
ALTER TABLE assistant_run ALTER COLUMN status TYPE run_status USING status::run_status;
ALTER TABLE tool_invocation
  ALTER COLUMN effect TYPE tool_effect USING effect::tool_effect,
  ALTER COLUMN status TYPE invocation_status USING status::invocation_status;

ALTER TABLE conversation
  ADD CONSTRAINT conversation_archive_shape CHECK ((status = 'Archived') = (archived_at IS NOT NULL)),
  ADD CONSTRAINT conversation_archive_request_ck CHECK (
    (archive_request_id IS NULL AND archive_expected_revision IS NULL)
    OR (archive_request_id IS NOT NULL AND archive_expected_revision IS NOT NULL AND archive_expected_revision > 0 AND status = 'Archived'));
ALTER TABLE chat_message
  ADD CONSTRAINT message_request_role CHECK ((role = 'User') = (client_request_id IS NOT NULL));
ALTER TABLE assistant_run
  ADD CONSTRAINT run_response_shape CHECK ((status = 'Completed') = (response_message_id IS NOT NULL)),
  ADD CONSTRAINT run_finished_shape CHECK ((status IN ('Completed','Failed','Cancelled')) = (finished_at IS NOT NULL));
ALTER TABLE tool_invocation
  ADD CONSTRAINT invocation_effect_shape CHECK (
    (effect = 'Write' AND preview IS NOT NULL AND expected_source_revisions IS NOT NULL AND action_digest IS NOT NULL AND action_digest ~ '^[0-9a-f]{64}$' AND expires_at IS NOT NULL AND expires_at > created_at)
    OR (effect = 'Read' AND preview IS NULL AND action_digest IS NULL AND expires_at IS NULL)),
  ADD CONSTRAINT invocation_effect_status CHECK (
    (effect = 'Read' AND status NOT IN ('AwaitingConfirmation','Confirmed','Expired'))
    OR (effect = 'Write' AND status <> 'Prepared')),
  ADD CONSTRAINT invocation_finished_shape CHECK ((status IN ('Succeeded','Rejected','Failed','Expired','Cancelled')) = (finished_at IS NOT NULL));

CREATE UNIQUE INDEX one_active_run ON assistant_run (school_id, conversation_id)
  WHERE status IN ('Queued','Running','AwaitingConfirmation');
CREATE UNIQUE INDEX one_active_preview ON tool_invocation (school_id, conversation_id)
  WHERE effect = 'Write' AND status IN ('AwaitingConfirmation','Confirmed');
CREATE INDEX pending_lesson_recovery ON tool_invocation (recovery_after, started_at)
  WHERE effect = 'Write' AND status IN ('Executing','Unknown');
