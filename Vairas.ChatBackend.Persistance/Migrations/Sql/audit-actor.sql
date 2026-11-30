-- US-020: the school audit names who acted, through which channel, the exact request fingerprint and the confirmation.
-- Conversation identifiers, message text and tool arguments stay out of the audit.
DROP FUNCTION chat_audit(uuid,int);
CREATE FUNCTION chat_audit(request_school uuid,request_limit int)
RETURNS TABLE(operation_id uuid,tool text,outcome text,recorded_at timestamptz,actor_user_id uuid,channel text,request_digest text,
              requested_at timestamptz,confirmed_by_user_id uuid,confirmed_at timestamptz,error_code text)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT i.operation_id,i.tool_name::text,i.status::text,COALESCE(c.confirmed_at,i.created_at),v.owner_user_id,'MCP'::text,i.action_digest::text,
        i.created_at,c.confirmed_by_user_id,c.confirmed_at,i.error_code::text
 FROM public.tool_invocation i
 JOIN public.conversation v ON (v.school_id,v.id)=(i.school_id,i.conversation_id)
 LEFT JOIN public.action_confirmation c ON (c.school_id,c.conversation_id,c.invocation_id)=(i.school_id,i.conversation_id,i.id)
 WHERE i.school_id=request_school AND i.effect='Write'
 ORDER BY i.created_at DESC,i.id DESC LIMIT greatest(0,least(request_limit,100))
$$;
REVOKE ALL ON FUNCTION chat_audit(uuid,int) FROM PUBLIC;
-- Replacing the function drops its grants; restore the runtime grant where the role is already provisioned.
DO $$ BEGIN
 IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname='vairas_chat_runtime') THEN GRANT EXECUTE ON FUNCTION chat_audit(uuid,int) TO vairas_chat_runtime; END IF;
END $$;
