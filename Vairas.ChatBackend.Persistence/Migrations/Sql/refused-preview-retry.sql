-- A run may hold one confirmable preview. Attempts the owner refused are audit records: they neither count against that
-- limit nor are limited by it, so the assistant can propose another slot in the same answer and every refusal is kept.
CREATE OR REPLACE FUNCTION ai_guard() RETURNS trigger LANGUAGE plpgsql SET search_path = pg_catalog, public, pg_temp AS $$
DECLARE c conversation; r assistant_run; i tool_invocation; msg chat_message;
BEGIN
 IF TG_OP = 'DELETE' THEN
   RAISE EXCEPTION 'AI append-only/lifecycle rows: controlled erasure procedure required';
 END IF;
 IF NOT isfinite(NEW.created_at) AND TG_TABLE_NAME <> 'action_confirmation' THEN
   RAISE EXCEPTION 'finite creation time required';
 END IF;
 IF TG_TABLE_NAME = 'ai_model_deployment' THEN
   IF TG_OP='UPDATE' AND (to_jsonb(NEW)-'enabled') IS DISTINCT FROM (to_jsonb(OLD)-'enabled') THEN
     RAISE EXCEPTION 'deployment version immutable; create new version';
   END IF;
   RETURN NEW;
 END IF;
 IF TG_TABLE_NAME = 'conversation' THEN
   IF TG_OP='INSERT' AND (NEW.revision<>1 OR NEW.status<>'Open') THEN RAISE EXCEPTION 'new conversation shape'; END IF;
   IF TG_OP='UPDATE' THEN
     IF (to_jsonb(NEW)-ARRAY['title','status','revision','archived_at','archive_request_id','archive_expected_revision']) IS DISTINCT FROM
        (to_jsonb(OLD)-ARRAY['title','status','revision','archived_at','archive_request_id','archive_expected_revision']) OR NEW.revision<>OLD.revision+1 THEN
       RAISE EXCEPTION 'conversation identity/revision immutable';
     END IF;
     IF OLD.status='Archived' OR NEW.status NOT IN ('Open','Archived') THEN RAISE EXCEPTION 'archive terminal'; END IF;
     IF NEW.status='Archived' AND EXISTS(SELECT 1 FROM assistant_run WHERE school_id=NEW.school_id AND conversation_id=NEW.id AND status IN ('Queued','Running','AwaitingConfirmation')) THEN
       RAISE EXCEPTION 'cancel active run before archive';
     END IF;
   END IF;
   RETURN NEW;
 END IF;
 SELECT * INTO c FROM conversation WHERE school_id=NEW.school_id AND id=NEW.conversation_id FOR UPDATE;
 IF NOT FOUND THEN RAISE EXCEPTION 'conversation missing'; END IF;
 IF TG_TABLE_NAME='chat_message' THEN
   IF TG_OP='UPDATE' THEN RAISE EXCEPTION 'message append only'; END IF;
   IF c.status<>'Open' THEN RAISE EXCEPTION 'archived conversation'; END IF;
   IF NEW.sequence_no<>(SELECT COALESCE(MAX(sequence_no),0)+1 FROM chat_message WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id) THEN
     RAISE EXCEPTION 'message sequence must be next';
   END IF;
   RETURN NEW;
 END IF;
 IF TG_TABLE_NAME='assistant_run' THEN
   IF TG_OP='INSERT' THEN
     IF NEW.execution_profile<>c.execution_profile OR c.status<>'Open' OR NEW.status<>'Queued' OR NEW.revision<>1 OR NEW.started_at IS NOT NULL THEN RAISE EXCEPTION 'new run shape'; END IF;
     PERFORM 1 FROM ai_model_deployment WHERE id=NEW.model_deployment_id AND enabled;
     IF NOT FOUND THEN RAISE EXCEPTION 'deployment disabled'; END IF;
   ELSE
     IF (to_jsonb(NEW)-ARRAY['status','revision','response_message_id','input_tokens','output_tokens','error_code','started_at','finished_at','recovery_after']) IS DISTINCT FROM
        (to_jsonb(OLD)-ARRAY['status','revision','response_message_id','input_tokens','output_tokens','error_code','started_at','finished_at','recovery_after']) OR NEW.revision<>OLD.revision+1 THEN RAISE EXCEPTION 'run identity/revision'; END IF;
     IF OLD.status IN ('Completed','Failed','Cancelled') THEN RAISE EXCEPTION 'run terminal'; END IF;
     IF NOT ((OLD.status='Queued' AND NEW.status IN ('Running','Failed','Cancelled')) OR
       (OLD.status='Running' AND NEW.status IN ('Running','AwaitingConfirmation','Completed','Failed','Cancelled')) OR
       (OLD.status='AwaitingConfirmation' AND NEW.status IN ('Running','Failed','Cancelled'))) THEN RAISE EXCEPTION 'run transition'; END IF;
     IF OLD.started_at IS NOT NULL AND NEW.started_at IS DISTINCT FROM OLD.started_at THEN RAISE EXCEPTION 'run start immutable'; END IF;
   END IF;
   SELECT * INTO msg FROM chat_message WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND id=NEW.trigger_message_id;
   IF NOT FOUND OR msg.role<>'User' THEN RAISE EXCEPTION 'run trigger must be User'; END IF;
   IF NEW.status IN ('Running','AwaitingConfirmation','Completed') AND NEW.started_at IS NULL THEN RAISE EXCEPTION 'run start required'; END IF;
   IF NEW.status='Completed' THEN
     SELECT * INTO msg FROM chat_message WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND id=NEW.response_message_id;
     IF NOT FOUND OR msg.role<>'Assistant' THEN RAISE EXCEPTION 'run response must be Assistant'; END IF;
     IF msg.sequence_no <= (SELECT sequence_no FROM chat_message WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND id=NEW.trigger_message_id) THEN RAISE EXCEPTION 'response precedes trigger'; END IF;
     IF EXISTS(SELECT 1 FROM tool_invocation WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND run_id=NEW.id AND status NOT IN ('Succeeded','Rejected','Failed','Expired','Cancelled') AND NOT (NEW.execution_profile IN ('PreviewOnlyV1','ConfirmedLessonActionsV1') AND effect='Write' AND status IN ('AwaitingConfirmation','Confirmed'))) THEN RAISE EXCEPTION 'unresolved tool prevents completion'; END IF;
   END IF;
   RETURN NEW;
 END IF;
 IF TG_TABLE_NAME='tool_invocation' THEN
   SELECT * INTO r FROM assistant_run WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND id=NEW.run_id;
   IF NOT FOUND THEN RAISE EXCEPTION 'run missing'; END IF;
   IF TG_OP='INSERT' THEN
     IF c.status<>'Open' OR r.status<>'Running' OR NEW.revision<>1 OR NEW.started_at IS NOT NULL OR
       (NEW.effect='Read' AND NEW.status<>'Prepared') OR (NEW.effect='Write' AND NEW.status NOT IN ('AwaitingConfirmation','Rejected')) OR (NEW.status='Rejected' AND NEW.error_code IS NULL) THEN RAISE EXCEPTION 'new invocation shape'; END IF;
     IF NEW.effect='Write' AND (EXISTS(SELECT 1 FROM tool_invocation WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND run_id=NEW.run_id AND effect='Write' AND status<>'Rejected' AND NEW.status<>'Rejected') OR
       EXISTS(SELECT 1 FROM tool_invocation WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND effect='Write' AND status IN ('Executing','Unknown'))) THEN RAISE EXCEPTION 'write admission blocked'; END IF;
   ELSE
     IF (to_jsonb(NEW)-ARRAY['status','revision','result_reference','result_summary','error_code','started_at','finished_at','recovery_after']) IS DISTINCT FROM
       (to_jsonb(OLD)-ARRAY['status','revision','result_reference','result_summary','error_code','started_at','finished_at','recovery_after']) OR NEW.revision<>OLD.revision+1 THEN RAISE EXCEPTION 'invocation payload/revision immutable'; END IF;
     IF NOT ((OLD.status='Prepared' AND NEW.status IN ('Executing','Rejected','Failed','Cancelled')) OR
       (OLD.status='AwaitingConfirmation' AND NEW.status IN ('Confirmed','Expired','Rejected','Cancelled')) OR
       (OLD.status='Confirmed' AND NEW.status IN ('Executing','Expired','Rejected','Cancelled')) OR
       (OLD.status='Executing' AND NEW.status IN ('Succeeded','Rejected','Failed','Unknown')) OR
       (OLD.status='Unknown' AND NEW.status IN ('Succeeded','Rejected','Failed')) OR
       (OLD.status IN ('Executing','Unknown') AND NEW.status=OLD.status AND NEW.recovery_after IS DISTINCT FROM OLD.recovery_after)) THEN RAISE EXCEPTION 'invocation transition'; END IF;
     IF OLD.started_at IS NOT NULL AND NEW.started_at IS DISTINCT FROM OLD.started_at THEN RAISE EXCEPTION 'invocation start immutable'; END IF;
     IF NEW.status='Executing' AND OLD.status<>'Executing' THEN
       IF NEW.effect='Write' AND r.execution_profile='PreviewOnlyV1' THEN RAISE EXCEPTION 'business dispatch disabled'; END IF;
       IF (r.status<>'Running' AND NOT (NEW.effect='Write' AND r.execution_profile='ConfirmedLessonActionsV1' AND r.status='Completed')) OR c.status<>'Open' OR NEW.started_at IS NULL THEN RAISE EXCEPTION 'dispatch run/start'; END IF;
       IF NEW.effect='Write' AND (NEW.expires_at<=clock_timestamp() OR EXISTS(SELECT 1 FROM tool_invocation WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND id<>NEW.id AND effect='Write' AND status IN ('Executing','Unknown'))) THEN RAISE EXCEPTION 'dispatch expired/blocked'; END IF;
     END IF;
     IF NEW.status='Expired' AND NEW.expires_at>clock_timestamp() THEN RAISE EXCEPTION 'not yet expired'; END IF;
     IF NEW.effect='Write' AND NEW.status IN ('Confirmed','Executing') THEN
       PERFORM 1 FROM action_confirmation WHERE school_id=NEW.school_id AND conversation_id=NEW.conversation_id AND invocation_id=NEW.id AND confirmed_digest=NEW.action_digest AND confirmed_by_user_id=c.owner_user_id AND confirmed_at<NEW.expires_at;
       IF NOT FOUND THEN RAISE EXCEPTION 'exact confirmation required'; END IF;
     END IF;
   END IF;
   RETURN NEW;
 END IF;
 RAISE EXCEPTION 'unknown guarded table';
END $$;

-- Confirmation table has no created_at; dedicated guard.
