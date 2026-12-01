-- AC-052: the page boundary is the pair (requested_at, operation_id), so entries requested at the same instant as the
-- last one shown are not skipped.
DROP FUNCTION chat_audit_page(uuid,int,timestamptz,text,text,uuid);
CREATE FUNCTION chat_audit_page(request_school uuid,request_limit int,request_before timestamptz,request_before_operation uuid,request_outcome text,request_tool text,request_operation uuid)
RETURNS TABLE(operation_id uuid,tool text,outcome text,recorded_at timestamptz,actor_user_id uuid,channel text,request_digest text,
              requested_at timestamptz,confirmed_by_user_id uuid,confirmed_at timestamptz,error_code text)
LANGUAGE sql STABLE SECURITY DEFINER SET search_path=pg_catalog,public AS $$
 SELECT i.operation_id,i.tool_name::text,i.status::text,COALESCE(c.confirmed_at,i.created_at),v.owner_user_id,'MCP'::text,i.action_digest::text,
        i.created_at,c.confirmed_by_user_id,c.confirmed_at,i.error_code::text
 FROM public.tool_invocation i
 JOIN public.conversation v ON (v.school_id,v.id)=(i.school_id,i.conversation_id)
 LEFT JOIN public.action_confirmation c ON (c.school_id,c.conversation_id,c.invocation_id)=(i.school_id,i.conversation_id,i.id)
 WHERE i.school_id=request_school AND i.effect='Write'
   AND (request_before IS NULL
        OR i.created_at<request_before
        OR (request_before_operation IS NOT NULL AND i.created_at=request_before AND i.operation_id<request_before_operation))
   AND (request_outcome IS NULL OR i.status::text=request_outcome)
   AND (request_tool IS NULL OR i.tool_name::text=request_tool)
   AND (request_operation IS NULL OR i.operation_id=request_operation)
 ORDER BY i.created_at DESC,i.operation_id DESC LIMIT greatest(0,least(request_limit,100))
$$;
REVOKE ALL ON FUNCTION chat_audit_page(uuid,int,timestamptz,uuid,text,text,uuid) FROM PUBLIC;
DO $$ BEGIN
 IF EXISTS(SELECT 1 FROM pg_roles WHERE rolname='vairas_chat_runtime') THEN GRANT EXECUTE ON FUNCTION chat_audit_page(uuid,int,timestamptz,uuid,text,text,uuid) TO vairas_chat_runtime; END IF;
END $$;
