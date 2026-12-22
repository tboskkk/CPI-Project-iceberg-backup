using hg.ApiWebKit;
using LitJson;
using System;
using System.Reflection;
using UnityEngine;

namespace ClubPenguin.Net.Client.Converters
{
	public class SerializeLitJson : IValueConverter
	{
		public object Convert(object input, FieldInfo targetField, out bool successful, params object[] parameters)
		{
			successful = false;
			if (input == null)
			{
				return null;
			}
			try
			{
				string result = (!(input is string)) ? JsonMapper.ToJson(input) : (input as string);
				successful = true;
				return result;
			}
			catch (Exception ex)
			{
				// Debug.LogError because Configuration.Log ends in a Log call that is compiled out of normal builds.
				// Types and stack only: the message could quote the player's data.
				Debug.LogError("(SerializeLitJson)(Convert) Failure on field '" + targetField.Name + "' of type " + input.GetType() + " : " + ex.GetType() + "\n" + ex.StackTrace);
				if (ex.InnerException != null)
				{
					Debug.LogError("(SerializeLitJson)(Convert) Failure-Inner : " + ex.InnerException.GetType() + "\n" + ex.InnerException.StackTrace);
				}
				return null;
			}
		}
	}
}
