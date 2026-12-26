-- An idempotency key belongs to one request of a person, in whichever school it was used. Row-level security shows a
-- person only the conversations of the current school, so the service asks these functions whether the key is
-- already taken. The lock makes two requests with the same key wait for each other, also when they name different
-- schools; it lasts until the transaction of the caller ends.
CREATE FUNCTION chat_creation_key_used(request_user uuid,request_key uuid) RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
 PERFORM pg_advisory_xact_lock(hashtextextended('creation:'||request_user::text||':'||request_key::text,0));
 RETURN EXISTS(SELECT 1 FROM public.conversation WHERE owner_user_id=request_user AND creation_request_id=request_key);
END $$;
CREATE FUNCTION chat_archive_key_used(request_user uuid,request_key uuid) RETURNS boolean
LANGUAGE plpgsql VOLATILE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
BEGIN
 PERFORM pg_advisory_xact_lock(hashtextextended('archive:'||request_user::text||':'||request_key::text,0));
 RETURN EXISTS(SELECT 1 FROM public.conversation WHERE owner_user_id=request_user AND archive_request_id=request_key);
END $$;
REVOKE ALL ON FUNCTION chat_creation_key_used(uuid,uuid),chat_archive_key_used(uuid,uuid) FROM PUBLIC;
DO $$ BEGIN
 IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname='vairas_chat_runtime') THEN GRANT EXECUTE ON FUNCTION chat_creation_key_used(uuid,uuid),chat_archive_key_used(uuid,uuid) TO vairas_chat_runtime; END IF;
END $$;
