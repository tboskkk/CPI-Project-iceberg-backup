using hg.ApiWebKit.converters;
using hg.ApiWebKit.core.attributes;
using hg.ApiWebKit.core.http;
using System;
using System.Reflection;
using UnityEngine;

namespace hg.ApiWebKit.mappers
{
	[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
	public sealed class HttpRequestJsonBodyAttribute : HttpMappedValueAttribute
	{
		public HttpRequestJsonBodyAttribute()
			: base(MappingDirection.REQUEST, null)
		{
			Type type = typeof(SerializeLitJson);
			if (Configuration.HasSetting("default-json-serializer"))
			{
				type = Configuration.GetSetting<Type>("default-json-serializer");
			}
			Configuration.LogInternal(string.Concat("HttpRequestJsonBodyAttribute configured to use '", type, "' for serialization."), LogSeverity.VERBOSE);
			Converter = type;
		}

		public override void OnRequestResolveModel(string name, object value, ref HttpRequestModel model, HttpOperation operation, FieldInfo fi)
		{
			if (value == null && fi.GetValue(operation) != null)
			{
				// There was something to send, but it couldn't be written. The serializer has logged why.
				// Debug.LogError because the game's own Log calls are compiled out of normal builds.
				Debug.LogError("Request not sent: " + operation.GetType().Name + "." + fi.Name + " could not be written as JSON.");
				operation.BodyWriteFailed();
				return;
			}
			model.SetStringBody((value != null) ? ((string)value) : "{}");
		}
	}
}
